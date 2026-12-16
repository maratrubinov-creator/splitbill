// Расчёт и его запись в JSON. Формат совпадает с прежними версиями.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace SplitBill
{
    public class Meeting
    {
        public string Id;
        public DateTime Created;
        public string Title = "";
        public SortedDictionary<int, string> People = new SortedDictionary<int, string>();
        public List<Venue> Venues = new List<Venue>();
        public int NextId;

        public static Meeting Create()
        {
            var now = DateTime.Now;
            return new Meeting { Id = now.Ticks.ToString(), Created = now };
        }

        public bool IsEmpty { get { return People.Count == 0 && Venues.Count == 0; } }
        public string Date { get { return Created.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture); } }
        public string Name { get { return Title.Length == 0 ? "Расчёт от " + Date : Title; } }
        public int Total { get { return (int)Math.Min(Venues.Sum(v => (long)v.Total), int.MaxValue); } }

        public Dictionary<string, object> ToJson()
        {
            return new Dictionary<string, object>
            {
                {"id", Id},
                {"created", Created.ToString("yyyy-MM-ddTHH:mm:ss.fff", CultureInfo.InvariantCulture)},
                {"title", Title},
                {"nextId", NextId},
                {"people", People.ToDictionary(p => p.Key.ToString(), p => (object)p.Value)},
                {"venues", Venues.Select(v => new Dictionary<string, object>
                    {
                        {"name", v.Name},
                        {"payer", v.Payer},
                        {"mode", v.Mode.ToString()},
                        {"amount", v.Amount},
                        {"present", v.Present.ToArray()},
                        {"items", v.Items.Select(i => new Dictionary<string, object>
                            {
                                {"name", i.Name},
                                {"price", i.Price},
                                {"eaters", i.Eaters.ToArray()},
                            }).ToArray()},
                    }).ToArray()},
            };
        }

        /// Бросает исключение, если запись повреждена.
        public static Meeting FromJson(object json)
        {
            var map = (IDictionary<string, object>)json;
            var meeting = new Meeting
            {
                Id = (string)map["id"],
                Created = DateTime.Parse((string)map["created"], CultureInfo.InvariantCulture),
                Title = (string)map["title"],
                NextId = Convert.ToInt32(map["nextId"]),
            };
            foreach (var p in (IDictionary<string, object>)map["people"])
                meeting.People[int.Parse(p.Key)] = (string)p.Value;
            foreach (IDictionary<string, object> v in (IEnumerable)map["venues"])
            {
                var venue = new Venue((string)v["name"], Convert.ToInt32(v["payer"]))
                {
                    Mode = (SplitMode)Enum.Parse(typeof(SplitMode), (string)v["mode"]),
                    Amount = Convert.ToInt32(v["amount"]),
                    Present = new HashSet<int>(Ints(v["present"])),
                };
                foreach (IDictionary<string, object> i in (IEnumerable)v["items"])
                    venue.Items.Add(new Item((string)i["name"], Convert.ToInt32(i["price"]), Ints(i["eaters"])));
                meeting.Venues.Add(venue);
            }
            return meeting;
        }

        static IEnumerable<int> Ints(object list)
        {
            return ((IEnumerable)list).Cast<object>().Select(Convert.ToInt32);
        }
    }
}
