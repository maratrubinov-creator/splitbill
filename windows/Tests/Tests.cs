// Проверки логики: расчёты, чеки, сохранение и перенос истории. Данные выдуманные.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;

namespace SplitBill
{
    static class Tests
    {
        static int failed;

        static void Check(bool ok, string name)
        {
            Console.WriteLine((ok ? "ok    " : "FAIL  ") + name);
            if (!ok) failed++;
        }

        static string Show(Receipt r)
        {
            return string.Join("; ", r.Items.Select(i => i.Name + "=" + i.Price));
        }

        static bool Rejected(string text)
        {
            try { Receipt.Parse(text); return false; }
            catch (ReceiptError) { return true; }
        }

        static string Json(int total, int operation = 1)
        {
            return "[{\"ticket\":{\"document\":{\"receipt\":{\"retailPlace\":\"Бар «Пример»\",\"operationType\":" + operation
                + ",\"totalSum\":" + total + ",\"items\":["
                + "{\"name\":\"Пальчики\",\"price\":57200,\"quantity\":2,\"sum\":114400},"
                + "{\"name\":\"Яблоко 0,5\",\"price\":126200,\"quantity\":0.5,\"sum\":63100},"
                + "{\"name\":\"морс\",\"price\":30000,\"quantity\":1,\"sum\":30000}]}}}}]";
        }

        const string Page = @"<html><body><table><caption><ul><li>КАССОВЫЙ ЧЕК</li><li><b>Приход</b></li></ul></caption>
<thead><tr><th>№</th><th>Название</th></tr></thead><tbody>
<tr>
  <td>1</td>
  <td><span> Пальчики </span></td>
  <td class=""summ"">572.00</td><td>2.0</td><td class=""summ"">1,144.00</td>
</tr>
<tr><td colspan=""2"">НДС не облагается</td></tr>
<tr><td>2</td><td><span>Яблоко 0,5</span></td>
  <td class=""summ"">1,262.00</td><td>0.5</td><td class=""summ"">631.00</td></tr>
<tr><td colspan=""2""><h1>ИТОГО:</h1></td><td colspan=""3"" class=""summ""><h1>1,775.00</h1></td></tr>
<tr><td colspan=""5"">Пользователь: ООО &quot;Пример&quot;</td><tr>
<tr><td colspan=""5"">Место расчета: Бар «Пример»</td><tr>
<tr><th colspan=""5""</th><div></div></tr>
</tbody></table></body></html>";

        static Meeting Sample()
        {
            var m = new Meeting { Id = "1", Created = new DateTime(2026, 12, 14), NextId = 2 };
            m.People[0] = "Аня";
            m.People[1] = "Борис";
            var bar = new Venue("Бар", 0) { Mode = SplitMode.items };
            bar.Items.Add(new Item("Сидр", 500, new[] { 1 }));
            m.Venues.Add(bar);
            return m;
        }

        static int Main()
        {
            Check(Calc.Split(10000, new[] { 0, 1, 2 }).Values.Sum() == 10000, "копейки не теряются");

            var even = new Venue("Бар", 0) { Mode = SplitMode.items };
            even.Items.Add(new Item("а", 100, new[] { 0, 1, 2 }));
            even.Items.Add(new Item("б", 100, new[] { 0, 1, 2 }));
            Check(string.Join(",", Calc.Shares(even).Values) == "67,67,66", "лишние копейки достаются разным людям");

            var first = new Venue("1", 0) { Mode = SplitMode.items };
            first.Items.Add(new Item("Сидр", 50000, new[] { 1 }));
            first.Items.Add(new Item("Сидр", 60000, new[] { 2 }));
            first.Items.Add(new Item("Сидр", 100000, new[] { 0 }));
            var second = new Venue("2", 2) { Amount = 150000 };
            second.Present.UnionWith(new[] { 0, 1, 2 });
            var result = string.Join(" ", Calc.SettleDirect(new[] { first, second })
                .Select(t => t.From + ">" + t.To + ":" + t.Amount));
            Check(result == "1>0:50000 1>2:50000 2>0:10000", "прямые долги");

            var pizza = new Venue("Бар", 0) { Mode = SplitMode.items };
            pizza.Items.Add(new Item("Сидр", 50000, new[] { 1 }));
            pizza.Items.Add(new Item("Пицца", 90000, new[] { 0, 1, 2 }));
            var cafe = new Venue("Кафе", 0) { Amount = 100 };
            cafe.Present.UnionWith(new[] { 0, 1 });
            var report = string.Join("; ", Calc.PersonReport(new[] { pizza, cafe }, 1)
                .Select(p => p.Venue + ": " + string.Join(", ", p.Lines.Select(l => l.Item1 + "=" + l.Item2))));
            Check(report == "Бар: Сидр=50000, Пицца (900,00\u00A0₽ на 3)=30000; Кафе: Чек поровну (1,00\u00A0₽ на 2)=50"
                && Calc.PersonReport(new[] { pizza }, 9).Count == 0, "сводка по участникам");

            Check(Calc.ParseAmount("1 500,5") == 150050 && Calc.ParseAmount("abc") == null
                && Calc.ParseAmount("-1") == null && Calc.Format(150050) == "1\u00A0500,50\u00A0₽" && Calc.Format(5) == "0,05\u00A0₽"
                && Calc.FormatPlain(150050) == "1500,50" && Calc.ParseAmount(Calc.Format(150050)) == 150050, "разбор сумм");

            var r = Receipt.Parse(Json(207500)).Single();
            Check(r.Place == "Бар «Пример»" && r.Excess == 0
                && Show(r) == "Пальчики × 2=114400; Яблоко 0,5=63100; Морс=30000", "чек из JSON");
            var h = Receipt.Parse(Page).Single();
            Check(h.Place == "Бар «Пример»" && h.Excess == 0
                && Show(h) == "Пальчики × 2=114400; Яблоко 0,5=63100", "чек из HTML");
            Check(Receipt.Parse(Json(217500)).Single().Items.Last().Price == 10000
                && Receipt.Parse(Json(200000)).Single().Excess == 7500, "расхождение с итогом чека");
            Check(new[] { "привет", "{", "[]", "<html></html>", Json(207500, 2) }.All(Rejected), "не чек и возврат отклоняются");

            var big = new List<Item>
            {
                new Item("a", 1000000000), new Item("b", 1000000000),
                new Item("c", 1000000000),
            };
            Check(Calc.ItemsTotal(big) == int.MaxValue, "суммы: переполнение обрезается, а не уходит в минус");
            using (var rsa = new System.Security.Cryptography.RSACryptoServiceProvider(2048))
            {
                var data = new byte[] { 1, 2, 3, 4, 5 };
                var key = rsa.ExportParameters(false);
                var sig = rsa.SignData(data, System.Security.Cryptography.CryptoConfig.MapNameToOID("SHA256"));
                var other = new byte[] { 1, 2, 3, 4, 6 };
                Check(UpdateInfo.VerifySignature(data, sig, key.Modulus, key.Exponent)
                    && !UpdateInfo.VerifySignature(other, sig, key.Modulus, key.Exponent)
                    && !UpdateInfo.VerifySignature(data, new byte[256], key.Modulus, key.Exponent),
                    "обновление: подпись проверяется, чужой файл отклоняется");
            }
            var zipDir = Path.Combine(Path.GetTempPath(), "splitbill-zip-" + Guid.NewGuid());
            Directory.CreateDirectory(zipDir);
            try
            {
                var good = Path.Combine(zipDir, "good.zip");
                var fake = Path.Combine(zipDir, "fake.zip");
                var program = new byte[20000];
                program[0] = (byte)'M';
                program[1] = (byte)'Z';
                Action<string, byte[]> pack = (zip, bytes) =>
                {
                    using (var archive = System.IO.Compression.ZipFile.Open(zip, System.IO.Compression.ZipArchiveMode.Create))
                    using (var stream = archive.CreateEntry("splitbill.exe").Open())
                        stream.Write(bytes, 0, bytes.Length);
                };
                pack(good, program);
                pack(fake, new byte[20000]);
                var target = Path.Combine(zipDir, "out.exe");
                UpdateInfo.ExtractExe(good, target);
                var bad = false;
                try { UpdateInfo.ExtractExe(fake, target + "2"); } catch (ApplicationException) { bad = true; }
                Check(File.ReadAllBytes(target).Length == 20000 && bad && !File.Exists(target + "2"),
                    "обновление: exe достаётся из архива, чужой файл отклоняется");
            }
            finally
            {
                Directory.Delete(zipDir, true);
            }

            var dir = Path.Combine(Path.GetTempPath(), "splitbill-test-" + Guid.NewGuid());
            try
            {
                var json = new JavaScriptSerializer();
                var old = Path.Combine(dir, "io.github.maratrubinovcreator", "splitbill");
                Directory.CreateDirectory(old);
                File.WriteAllText(Path.Combine(old, "shared_preferences.json"), json.Serialize(new Dictionary<string, object>
                {
                    {"flutter.history", json.Serialize(new object[] { Sample().ToJson(), new Dictionary<string, object> { {"id", "x"} } })},
                    {"flutter.current", "1"},
                    {"flutter.theme", "dark"},
                }));
                var store = Store.Open(dir);
                Check(store.History.Count == 1 && store.Current.People[1] == "Борис" && store.Theme == ThemeMode.dark,
                    "история прежней версии переносится");
                Check(store.Backup != null, "повреждённый расчёт не прячет остальные");

                store.Current.Title = "Пятница";
                store.Changed();
                var again = Store.Open(dir);
                Check(again.Current.Title == "Пятница" && again.Current.Total == 500 && again.Backup != null,
                    "история сохраняется и читается");

                var venue = again.Current.Venues[0];
                again.Current.Venues.Clear();
                again.RestoreVenue(again.Current, 0, venue);
                Check(again.Current.Venues.Count == 1, "удалённое заведение возвращается");
            }
            finally
            {
                Directory.Delete(dir, true);
            }
            var tip = new Venue("Бар", 0) { Mode = SplitMode.items, Adjust = 4000 };
            tip.Items.Add(new Item("a", 30000, new[] { 0 }));
            tip.Items.Add(new Item("b", 10000, new[] { 1 }));
            var tipShares = Calc.Shares(tip);
            Check(tip.Total == 44000 && tipShares[0] == 33000 && tipShares[1] == 11000, "чаевые делятся пропорционально");
            var odd = true;
            foreach (var adjust in new[] { 1, 7, 100, -1, -333 })
            {
                var v = new Venue("x", 0) { Amount = 1000, Adjust = adjust };
                v.Present.UnionWith(new[] { 0, 1, 2 });
                odd &= Calc.Shares(v).Values.Sum() == v.Total;
            }
            Check(odd, "с чаевыми и скидкой копейки не теряются");
            var cafe2 = new Venue("Кафе", 0) { Amount = 10000, Adjust = -2000 };
            cafe2.Present.UnionWith(new[] { 0, 1 });
            var line = Calc.PersonReport(new[] { cafe2 }, 1).Single().Lines.Last();
            Check(line.Item1 == "Скидка" && line.Item2 == -1000, "скидка видна в сводке");

            var talk = new Meeting { Id = "9", Created = new DateTime(2026, 12, 14), NextId = 2 };
            talk.People[0] = "Саша";
            talk.People[1] = "Паша";
            var bar2 = new Venue("Бар", 0) { Amount = 100000 };
            bar2.Present.UnionWith(new[] { 0, 1 });
            talk.Venues.Add(bar2);
            var transfer = Calc.SettleDirect(talk.Venues).Single();
            var text = Calc.ShareText(talk, "Саша", "+7 900");
            Check(text.Contains("• Паша → Саша") && text.Contains("Реквизиты для перевода (Саша): +7 900"), "текст итога с реквизитами");
            talk.TogglePaid(transfer);
            text = Calc.ShareText(talk, "Саша", "+7 900");
            Check(talk.IsPaid(transfer) && text.Contains("✓ Паша → Саша") && text.Contains("Все переводы сделаны")
                && !text.Contains("Реквизиты"), "отметка «переведено»");
            bar2.Amount = 120000;
            Check(!talk.IsPaid(Calc.SettleDirect(talk.Venues).Single()), "отметка сбрасывается при смене суммы");
            var round = Meeting.FromJson(new JavaScriptSerializer().DeserializeObject(
                new JavaScriptSerializer().Serialize(talk.ToJson())));
            Check(round.Paid.Count == 1 && round.Venues[0].Adjust == 0, "отметки сохраняются");

            var qr = QrReceipt.Parse("t=20261214T1830&s=1775.50&fn=9999&i=1&fp=2&n=1");
            var qrBad = false;
            try { QrReceipt.Parse("hello"); } catch (ReceiptError) { qrBad = true; }
            Check(qr.Amount == 177550 && qr.Place == "Чек от 14.12.2026" && qrBad, "QR чека: сумма и дата");

            var backupDir = Path.Combine(Path.GetTempPath(), "splitbill-backup-" + Guid.NewGuid());
            try
            {
                var a = Store.Open(Path.Combine(backupDir, "a"));
                a.Show(Sample()); a.Changed();
                a.RememberFriend("Аня");
                var file = a.ExportJson();
                var b = Store.Open(Path.Combine(backupDir, "b"));
                var added = b.ImportJson(file);
                var again2 = b.ImportJson(file);
                Check(added >= 1 && again2 == 0 && b.Friends.Contains("Аня"), "копия истории переносится без дублей");
                var bad = false;
                try { b.ImportJson("{\"app\":\"other\"}"); } catch (Exception) { bad = true; }
                Check(bad, "чужой файл не принимается");
            }
            finally { try { Directory.Delete(backupDir, true); } catch (Exception) { } }

            return failed == 0 ? 0 : 1;
        }
    }
}
