// Разбор электронного чека ФНС из файла JSON или HTML.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace SplitBill
{
    public class ReceiptError : Exception
    {
        public ReceiptError(string message) : base(message) { }
    }

    public class Receipt
    {
        public string Place;
        public List<Item> Items;
        /// На сколько сумма позиций больше итога чека; обычно 0.
        public int Excess;

        class Line
        {
            public string Name;
            public double Quantity;
            public long Sum;
        }

        /// Все чеки продажи из файла. В JSON их может быть несколько.
        public static List<Receipt> Parse(string text)
        {
            var body = text.TrimStart('﻿').Trim();
            var result = new List<Receipt>();
            try
            {
                if (body.StartsWith("{") || body.StartsWith("["))
                    Walk(new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.DeserializeObject(body), result, 0);
                else if (body.StartsWith("<"))
                    FromHtml(body, result);
            }
            catch (ReceiptError) { throw; }
            catch (Exception) { throw new ReceiptError("Файл чека повреждён"); }
            if (result.Count == 0)
                throw new ReceiptError("В файле не нашлось чека. Нужен файл JSON или HTML");
            return result;
        }

        static void Walk(object node, List<Receipt> result, int depth)
        {
            if (depth > 30) return;
            var map = node as IDictionary<string, object>;
            if (map == null)
            {
                var list = node as IEnumerable;
                if (list != null && !(node is string))
                    foreach (var child in list) Walk(child, result, depth + 1);
                return;
            }
            object items, total, value;
            if (!map.TryGetValue("items", out items) || !(items is IEnumerable)
                || !map.TryGetValue("totalSum", out total) || !IsNumber(total))
            {
                foreach (var child in map.Values) Walk(child, result, depth + 1);
                return;
            }
            // 1 означает продажу; возвраты не добавляем.
            if (map.TryGetValue("operationType", out value) && Convert.ToInt32(value) != 1) return;
            var lines = new List<Line>();
            foreach (var entry in (IEnumerable)items)
            {
                var i = entry as IDictionary<string, object>;
                object sum, name, quantity;
                if (i == null || !i.TryGetValue("sum", out sum) || !IsNumber(sum)) continue;
                i.TryGetValue("name", out name);
                lines.Add(new Line
                {
                    Name = Convert.ToString(name),
                    Quantity = i.TryGetValue("quantity", out quantity) && IsNumber(quantity)
                        ? Convert.ToDouble(quantity, CultureInfo.InvariantCulture) : 1,
                    Sum = (long)Math.Round(Convert.ToDouble(sum, CultureInfo.InvariantCulture)),
                });
            }
            object place;
            if (!map.TryGetValue("retailPlace", out place) || place == null) map.TryGetValue("user", out place);
            Add(result, Convert.ToString(place), lines,
                (long)Math.Round(Convert.ToDouble(total, CultureInfo.InvariantCulture)));
        }

        static bool IsNumber(object o)
        {
            return o is int || o is long || o is decimal || o is double;
        }

        static string Plain(string html)
        {
            return WebUtility.HtmlDecode(Regex.Replace(html, "<[^>]*>", "")).Replace(' ', ' ').Trim();
        }

        /// "1,144.00" -> 114400.
        static long? Money(string text)
        {
            double value;
            var clean = Regex.Replace(text, @"[\s,]", "");
            return double.TryParse(clean, NumberStyles.Float, CultureInfo.InvariantCulture, out value)
                ? (long)Math.Round(value * 100) : (long?)null;
        }

        static void FromHtml(string body, List<Receipt> result)
        {
            const RegexOptions options = RegexOptions.IgnoreCase | RegexOptions.Singleline;
            body = Regex.Replace(body, @"<(script|style)\b.*?</\1>", "", options);
            var caption = Regex.Match(body, @"<caption\b.*?</caption>", options).Value;
            if (caption.Contains("Возврат")) return;

            var lines = new List<Line>();
            long? total = null;
            string place = "", owner = "";
            foreach (var row in Regex.Split(body, @"<tr\b", RegexOptions.IgnoreCase).Skip(1))
            {
                var cells = Regex.Matches(row, @"<td\b[^>]*>(.*?)</td>", options)
                    .Cast<Match>().Select(m => Plain(m.Groups[1].Value)).ToList();
                if (cells.Count == 0) continue;
                int number;
                if (cells.Count == 5 && int.TryParse(cells[0], out number))
                {
                    var sum = Money(cells[4]);
                    double quantity;
                    if (!double.TryParse(cells[3], NumberStyles.Float, CultureInfo.InvariantCulture, out quantity))
                        quantity = 1;
                    if (sum != null) lines.Add(new Line { Name = cells[1], Quantity = quantity, Sum = sum.Value });
                }
                else if (cells[0].StartsWith("ИТОГО")) total = Money(cells[cells.Count - 1]);
                else if (cells[0].StartsWith("Место расчета:")) place = cells[0].Substring("Место расчета:".Length);
                else if (cells[0].StartsWith("Пользователь:")) owner = cells[0].Substring("Пользователь:".Length);
            }
            Add(result, place.Trim().Length == 0 ? owner : place, lines, total ?? lines.Sum(l => l.Sum));
        }

        static void Add(List<Receipt> result, string place, List<Line> lines, long total)
        {
            const long limit = 1000000000;
            var items = new List<Item>();
            long sum = 0;
            foreach (var line in lines)
            {
                if (line.Sum <= 0) continue;
                sum += line.Sum;
                if (line.Sum > limit || sum > limit) throw new ReceiptError("Слишком большие суммы в чеке");
                var name = Calc.Capitalize((line.Name ?? "").Trim());
                if (name.Length == 0) name = "Позиция";
                var q = line.Quantity;
                if (q > 1 && q == Math.Round(q)) name += " × " + (long)q;
                items.Add(new Item(name, (int)line.Sum));
            }
            if (items.Count == 0) return;
            if (total > sum && total <= limit) items.Add(new Item("Разница до итога чека", (int)(total - sum)));
            var title = (place ?? "").Trim();
            result.Add(new Receipt
            {
                Place = title.Length == 0 ? "Чек" : Calc.Capitalize(title),
                Items = items,
                Excess = sum > total ? (int)(sum - total) : 0,
            });
        }
        }

    /// Что есть в QR-коде кассового чека: дата и итоговая сумма (позиций там нет).
    public class QrReceipt
    {
        public string Place;
        public int Amount;

        /// Разбирает строку вида "t=20261214T1830&s=1775.00&fn=...&i=...&fp=...&n=1".
        public static QrReceipt Parse(string text)
        {
            var fields = new Dictionary<string, string>();
            foreach (var part in (text ?? "").Trim().Split('&'))
            {
                var at = part.IndexOf('=');
                if (at > 0) fields[part.Substring(0, at).Trim().ToLowerInvariant()] = part.Substring(at + 1).Trim();
            }
            string sum;
            int? amount = fields.TryGetValue("s", out sum) ? Calc.ParseAmount(sum) : null;
            if (amount == null) throw new ReceiptError("В QR-коде нет суммы чека: это не QR кассового чека");
            if (amount.Value > Calc.MaxTotal) throw new ReceiptError("Сумма чека слишком большая");
            string stamp;
            string place = "Чек по QR-коду";
            if (fields.TryGetValue("t", out stamp))
            {
                var m = System.Text.RegularExpressions.Regex.Match(stamp, @"^(\d{4})-?(\d{2})-?(\d{2})");
                if (m.Success) place = "Чек от " + m.Groups[3].Value + "." + m.Groups[2].Value + "." + m.Groups[1].Value;
            }
            return new QrReceipt { Place = place, Amount = amount.Value };
        }
    }
}
