// Всё, что сохраняется на компьютере: история и тема.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace SplitBill
{
    public enum ThemeMode { system, light, dark }

    public class Store
    {
        readonly string file; // null: ничего не записываем (снимки экранов)
        public List<Meeting> History = new List<Meeting>();
        public Meeting Current;
        public ThemeMode Theme = ThemeMode.system;
        /// Копия истории, часть которой не удалось прочитать.
        public string Backup;

        static JavaScriptSerializer Json()
        {
            return new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
        }

        /// appData — папка %APPDATA%.
        public static Store Open(string appData)
        {
            var file = Path.Combine(appData, "splitbill", "data.json");
            if (File.Exists(file)) return new Store(file, File.ReadAllText(file), false);
            // Первый запуск после прежних версий: забираем их данные.
            foreach (var company in new[] { "io.github.maratrubinovcreator", "com.example" })
            {
                var old = Path.Combine(appData, company, "splitbill", "shared_preferences.json");
                if (!File.Exists(old)) continue;
                var store = new Store(file, File.ReadAllText(old), true);
                if (store.History.Count > 0 || store.Backup != null)
                {
                    store.Save();
                    return store;
                }
            }
            return new Store(file, null, false);
        }

        public Store(string file, string data, bool old)
        {
            this.file = file;
            string currentId = null;
            if (data != null)
            {
                try
                {
                    var map = (IDictionary<string, object>)Json().DeserializeObject(data);
                    var prefix = old ? "flutter." : "";
                    object value;
                    ThemeMode theme;
                    if (map.TryGetValue(prefix + "theme", out value) && Enum.TryParse((string)value, out theme))
                        Theme = theme;
                    if (map.TryGetValue(prefix + "current", out value)) currentId = value as string;
                    if (map.TryGetValue(prefix + "history_broken", out value)) Backup = value as string;
                    if (map.TryGetValue(prefix + "history", out value)) LoadHistory((string)value);
                }
                catch (Exception)
                {
                    Backup = data;
                }
            }
            Current = History.FirstOrDefault(m => m.Id == currentId) ?? Meeting.Create();
        }

        void LoadHistory(string raw)
        {
            var broken = false;
            try
            {
                foreach (var m in (IEnumerable)Json().DeserializeObject(raw))
                {
                    try { History.Add(Meeting.FromJson(m)); }
                    catch (Exception) { broken = true; } // остальные расчёты всё равно читаем
                }
            }
            catch (Exception) { broken = true; }
            if (broken && Backup == null) Backup = raw;
        }

        /// Вызывается после любого изменения расчёта (по умолчанию текущего).
        public void Changed(Meeting meeting = null)
        {
            var one = meeting ?? Current;
            History.RemoveAll(m => m.Id == one.Id);
            if (!one.IsEmpty) History.Add(one);
            History = History.OrderByDescending(m => m.Created).ToList();
            Save();
        }

        /// Возвращает удалённое заведение, если его участники ещё на месте.
        public void RestoreVenue(Meeting meeting, int index, Venue venue)
        {
            if (meeting != Current && !History.Contains(meeting)) return;
            var used = new HashSet<int> { venue.Payer };
            if (venue.Mode == SplitMode.equal) used.UnionWith(venue.Present);
            else foreach (var item in venue.Items) used.UnionWith(item.Eaters);
            if (!used.All(meeting.People.ContainsKey)) return;
            meeting.Venues.Insert(Math.Max(0, Math.Min(index, meeting.Venues.Count)), venue);
            Changed(meeting);
        }

        public void Show(Meeting meeting)
        {
            Current = meeting;
            Save();
        }

        public void Delete(Meeting meeting)
        {
            History.Remove(meeting);
            if (meeting.Id == Current.Id) Current = Meeting.Create();
            Save();
        }

        public void SetTheme(ThemeMode theme)
        {
            Theme = theme;
            Save();
        }

        public void Save()
        {
            if (file == null) return;
            var data = new Dictionary<string, object>
            {
                {"theme", Theme.ToString()},
                {"current", Current.Id},
                {"history", Json().Serialize(History.Select(m => m.ToJson()).ToArray())},
            };
            if (Backup != null) data["history_broken"] = Backup;
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            // Сначала во временный файл, чтобы сбой не испортил историю.
            var tmp = file + ".tmp";
            File.WriteAllText(tmp, Json().Serialize(data), new UTF8Encoding(false));
            if (File.Exists(file)) File.Replace(tmp, file, null);
            else File.Move(tmp, file);
        }
    }
}
