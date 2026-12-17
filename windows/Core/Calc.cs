// Расчёты без интерфейса. Все суммы хранятся целым числом сотых долей,
// чтобы не было ошибок округления.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace SplitBill
{
    public enum SplitMode { equal, items }

    public class Item
    {
        public string Name;
        public int Price;
        public HashSet<int> Eaters = new HashSet<int>(); // кто это ел или пил

        public Item(string name, int price, IEnumerable<int> eaters = null)
        {
            Name = name;
            Price = price;
            if (eaters != null) Eaters.UnionWith(eaters);
        }
    }

    public class Venue
    {
        public string Name;
        public int Payer;
        public SplitMode Mode = SplitMode.equal;
        public int Amount; // сумма чека при делении поровну
        public HashSet<int> Present = new HashSet<int>();
        public List<Item> Items = new List<Item>();
        /// Разница между чеком и суммой позиций: чаевые или округление (плюс), скидка (минус).
        public int Adjust;

        public Venue(string name, int payer)
        {
            Name = name;
            Payer = payer;
        }

        /// Сумма по позициям или введённая сумма чека, без чаевых и скидок.
        public int Base
        {
            get { return Mode == SplitMode.equal ? Amount : Calc.ItemsTotal(Items); }
        }

        /// Сколько заплатил тот, кто платил по чеку.
        public int Total
        {
            get { return Math.Max(0, Base + Adjust); }
        }

        public Venue Copy()
        {
            return new Venue(Name, Payer)
            {
                Mode = Mode,
                Amount = Amount,
                Adjust = Adjust,
                Present = new HashSet<int>(Present),
                Items = Items.Select(i => new Item(i.Name, i.Price, i.Eaters)).ToList(),
            };
        }
    }

    public class Transfer
    {
        public int From, To, Amount;

        public Transfer(int from, int to, int amount)
        {
            From = from;
            To = to;
            Amount = amount;
        }
    }

    /// Что досталось человеку в одном заведении: подписи с суммами и их итог.
    public class VenuePart
    {
        public string Venue;
        public List<Tuple<string, int>> Lines = new List<Tuple<string, int>>();
        public int Total { get { return Lines.Sum(l => l.Item2); } }
    }

    public static class Calc
    {
        /// Траты участника по заведениям; заведения без его долей пропускаются.
        public static List<VenuePart> PersonReport(IEnumerable<Venue> venues, int id)
        {
            Func<string, int, int, string> label = (name, price, people) =>
                people > 1 ? name + " (" + Format(price) + " на " + people + ")" : name;
            var result = new List<VenuePart>();
            foreach (var venue in venues)
            {
                var part = new VenuePart { Venue = venue.Name };
                int value;
                var own = BaseShares(venue);
                if (venue.Mode == SplitMode.equal)
                {
                    if (own.TryGetValue(id, out value))
                        part.Lines.Add(Tuple.Create(label("Чек поровну", venue.Base, venue.Present.Count), value));
                }
                else
                {
                    var shares = ItemShares(venue);
                    for (var i = 0; i < venue.Items.Count; i++)
                    {
                        var item = venue.Items[i];
                        if (shares[i].TryGetValue(id, out value))
                            part.Lines.Add(Tuple.Create(label(item.Name, item.Price, item.Eaters.Count), value));
                    }
                }
                int mine, full;
                own.TryGetValue(id, out mine);
                Shares(venue).TryGetValue(id, out full);
                var extra = full - mine;
                if (part.Lines.Count > 0 && extra != 0)
                    part.Lines.Add(Tuple.Create(extra > 0 ? "Чаевые и разница по чеку" : "Скидка", extra));
                if (part.Lines.Count > 0) result.Add(part);
            }
            return result;
        }

        /// Делит сумму на людей. Остаток раздаётся по одной сотой,
        /// начиная с участника номер start.
        public static SortedDictionary<int, int> Split(int amount, ICollection<int> people, int start = 0)
        {
            var result = new SortedDictionary<int, int>();
            if (people.Count == 0) return result;
            var ids = people.OrderBy(i => i).ToList();
            var n = ids.Count;
            var each = amount / n;
            var rest = amount % n;
            for (var i = 0; i < n; i++)
                result[ids[i]] = each + ((((i - start) % n) + n) % n < rest ? 1 : 0);
            return result;
        }

        /// Доли по каждой позиции. Лишние сотые по очереди достаются разным людям.
        public static List<SortedDictionary<int, int>> ItemShares(Venue venue)
        {
            var start = 0;
            var result = new List<SortedDictionary<int, int>>();
            foreach (var item in venue.Items)
            {
                result.Add(Split(item.Price, item.Eaters, start));
                if (item.Eaters.Count > 0) start += item.Price % item.Eaters.Count;
            }
            return result;
        }

        /// Доли людей в чеке одного заведения. Чаевые и скидка делятся пропорционально долям.
        public static SortedDictionary<int, int> Shares(Venue venue)
        {
            var own = BaseShares(venue);
            return venue.Adjust == 0 ? own : ScaleShares(own, venue.Total);
        }

        /// Растягивает доли так, чтобы их сумма стала target. Остаток достаётся тем, у кого дробный хвост больше.
        public static SortedDictionary<int, int> ScaleShares(SortedDictionary<int, int> own, int target)
        {
            long sum = own.Values.Sum(v => (long)v);
            if (sum == 0) return own;
            var result = new SortedDictionary<int, int>();
            foreach (var p in own) result[p.Key] = (int)(p.Value * (long)target / sum);
            var rest = target - result.Values.Sum();
            var order = own.Keys.OrderByDescending(k => own[k] * (long)target % sum).ThenBy(k => k).ToList();
            for (var i = 0; rest > 0 && order.Count > 0; i++, rest--)
                result[order[i % order.Count]]++;
            return result;
        }

        /// Доли людей по ценам позиций, без чаевых и скидок.
        public static SortedDictionary<int, int> BaseShares(Venue venue)
        {
            if (venue.Mode == SplitMode.equal) return Split(venue.Amount, venue.Present);
            var result = new SortedDictionary<int, int>();
            foreach (var part in ItemShares(venue))
                foreach (var p in part)
                {
                    int old;
                    result.TryGetValue(p.Key, out old);
                    result[p.Key] = old + p.Value;
                }
            return result;
        }

        /// Прямые долги: каждый должен тому, кто за него платил.
        /// Встречные долги одной пары взаимно вычитаются.
        public static List<Transfer> SettleDirect(IEnumerable<Venue> venues)
        {
            // Ключ: пара (меньший id, больший id). Плюс: первый должен второму.
            var debts = new Dictionary<Tuple<int, int>, int>();
            foreach (var venue in venues)
                foreach (var share in Shares(venue))
                {
                    int id = share.Key, payer = venue.Payer;
                    if (id == payer) continue;
                    var key = Tuple.Create(Math.Min(id, payer), Math.Max(id, payer));
                    int old;
                    debts.TryGetValue(key, out old);
                    debts[key] = old + (id < payer ? share.Value : -share.Value);
                }
            return debts.Where(d => d.Value != 0)
                .Select(d => d.Value > 0
                    ? new Transfer(d.Key.Item1, d.Key.Item2, d.Value)
                    : new Transfer(d.Key.Item2, d.Key.Item1, -d.Value))
                .OrderBy(t => t.From).ThenBy(t => t.To).ToList();
        }

        /// Текст итога для отправки в мессенджер.
        public static string ShareText(Meeting meeting, string myName, string requisites)
        {
            var transfers = SettleDirect(meeting.Venues);
            var left = transfers.Where(t => !meeting.IsPaid(t)).ToList();
            var text = new System.Text.StringBuilder(meeting.Name).Append('\n');
            if (transfers.Count == 0) text.Append("Переводы не нужны\n");
            foreach (var t in transfers)
            {
                var done = meeting.IsPaid(t);
                text.Append(done ? "✓ " : "• ")
                    .Append(meeting.People[t.From]).Append(" → ").Append(meeting.People[t.To])
                    .Append(": ").Append(Format(t.Amount))
                    .Append(done ? " (переведено)" : "").Append('\n');
            }
            if (transfers.Count > 0)
                text.Append(left.Count == 0 ? "Все переводы сделаны" : "Осталось перевести: " + Format(left.Sum(t => t.Amount)));
            var me = (myName ?? "").Trim();
            var req = (requisites ?? "").Trim();
            if (req.Length > 0 && left.Any(t => me.Length == 0
                    || string.Equals(meeting.People[t.To], me, StringComparison.CurrentCultureIgnoreCase)))
                text.Append("\nРеквизиты для перевода").Append(me.Length > 0 ? " (" + me + ")" : "").Append(": ").Append(req);
            return text.ToString().Trim();
        }

        /// "1500", "1500,5", "99.90" -> сотые доли. null, если это не число.
        public static int? ParseAmount(string text)
        {
            var clean = Regex.Replace(text ?? "", @"[\s₽]", "").Replace(',', '.');
            double value;
            if (!double.TryParse(clean, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value)
                || value <= 0 || value > 1e7) return null;
            var cents = (int)Math.Round(value * 100, MidpointRounding.AwayFromZero);
            return cents > 0 ? cents : (int?)null;
        }

        /// Первая буква заглавная.
        public static string Capitalize(string text)
        {
            return string.IsNullOrEmpty(text) ? "" : char.ToUpper(text[0]) + text.Substring(1);
        }

        /// Для показа: "1 144,50 ₽". Копейки видны всегда.
        /// Предел суммы одного расчёта: 10 000 000 ₽ в копейках. Тогда все суммы помещаются в int.
        public const long MaxTotal = 1000000000L;

        /// Сумма позиций без переполнения: слишком большое значение обрезается, проверка при сохранении его отклонит.
        public static int ItemsTotal(IEnumerable<Item> items)
        {
            return (int)Math.Min(items.Sum(i => (long)i.Price), int.MaxValue);
        }

        public static string Format(int cents)
        {
            return FormatPlain(cents, true) + "\u00A0₽";
        }

        /// Для полей ввода: "1144,50", без знака рубля и пробелов.
        public static string FormatPlain(int cents, bool group = false)
        {
            var abs = Math.Abs((long)cents);
            var whole = (abs / 100).ToString(CultureInfo.InvariantCulture);
            if (group)
            {
                var parts = new List<string>();
                for (var end = whole.Length; end > 0; end -= 3)
                    parts.Insert(0, whole.Substring(Math.Max(0, end - 3), Math.Min(3, end)));
                whole = string.Join("\u00A0", parts);
            }
            return (cents < 0 ? "-" : "") + whole + "," + (abs % 100).ToString("00");
        }
    }
}
