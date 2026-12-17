using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace SplitBill
{
    static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            if (args.Length == 2 && args[0] == "--shots")
            {
                Shots.Save(args[1]);
                return 0;
            }
            // Проверка подмены файла на сборочной машине: без окон.
            if (args.Length == 2 && args[0] == "--update-from")
            {
                UpdateInfo.Apply(args[1], Application.ExecutablePath);
                return 0;
            }
            bool first;
            using (new Mutex(true, "splitbill-single-instance", out first))
            {
                if (!first)
                {
                    MessageBox.Show("Приложение уже запущено.", "Кто кому должен");
                    return 0;
                }
                Store store;
                try
                {
                    store = Store.Open(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData));
                }
                catch (Exception e)
                {
                    MessageBox.Show("Не удалось прочитать сохранённые расчёты: " + e.Message, "Кто кому должен");
                    return 1;
                }
                Application.Run(new MainForm(store));
            }
            return 0;
        }
    }

    /// Снимки окон с выдуманными данными для проверки интерфейса.
    static class Shots
    {
        public static void Save(string folder)
        {
            Directory.CreateDirectory(folder);
            foreach (var theme in new[] { ThemeMode.light, ThemeMode.dark })
            {
                var store = new Store(null, null, false) { Theme = theme };
                var m = store.Current;
                m.Created = new DateTime(2026, 12, 14);
                var names = new[] { "Аня", "Борис", "Вера", "Глеб" };
                for (var i = 0; i < names.Length; i++) m.People[i] = names[i];
                m.NextId = 4;
                var bar = new Venue("Бар", 0) { Mode = SplitMode.items };
                bar.Items.Add(new Item("Сидр", 50000, new[] { 1 }));
                bar.Items.Add(new Item("Пицца", 90000, new[] { 0, 1, 2 }));
                var cafe = new Venue("Кафе", 2) { Amount = 150000 };
                cafe.Present.UnionWith(new[] { 0, 1, 2, 3 });
                m.Venues.Add(bar);
                m.Venues.Add(cafe);
                store.Changed();

                var prefix = Path.Combine(folder, theme + "-");
                using (var form = new MainForm(store))
                {
                    form.Show();
                    Shoot(form, prefix + "1-calc.png");
                    form.Tab = 1;
                    form.Render();
                    Shoot(form, prefix + "2-history.png");
                    form.Tab = 2;
                    form.Render();
                    Shoot(form, prefix + "3-settings.png");
                    form.Tab = 0;
                    form.Render();
                    var colors = Palette.For(theme);
                    using (var dialog = new VenueDialog(colors, m.People, bar))
                    {
                        dialog.Show(form);
                        Shoot(dialog, prefix + "4-venue.png");
                        dialog.Hide();
                    }
                    using (var dialog = new ItemDialog(colors, bar.Items[0]))
                    {
                        dialog.Show(form);
                        Shoot(dialog, prefix + "5-item.png");
                        dialog.Hide();
                    }
                    using (var dialog = new MessageDialog(colors, "Удалить расчёт?", "«Расчёт от 14.12.2026» нельзя будет восстановить.", "Удалить", "Отмена"))
                    {
                        dialog.Show(form);
                        Shoot(dialog, prefix + "5b-confirm.png");
                        dialog.Hide();
                    }
                    form.Height = 1500;
                    Shoot(form, prefix + "6-calc-full.png");
                    form.ScrollToEnd();
                    Shoot(form, prefix + "7-by-people.png");
                    form.GroupByVenues();
                    form.ScrollToEnd();
                    Shoot(form, prefix + "8-by-venues.png");
                }
            }
        }

        /// Снимок с экрана: так видно ровно то, что видит человек.
        static void Shoot(Form form, string file)
        {
            form.Location = Point.Empty;
            form.TopMost = true;
            form.BringToFront();
            form.Activate();
            for (var i = 0; i < 10; i++)
            {
                Application.DoEvents();
                Thread.Sleep(50);
            }
            using (var image = new Bitmap(form.Width, form.Height))
            {
                using (var g = Graphics.FromImage(image))
                    g.CopyFromScreen(form.Location, Point.Empty, form.Size);
                image.Save(file, ImageFormat.Png);
            }
        }
    }
}
