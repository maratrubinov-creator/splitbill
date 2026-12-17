// Главное окно: расчёт, история, настройки.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

namespace SplitBill
{
    public class MainForm : Form
    {
        readonly Store store;
        Palette colors;
        Scroller scroller;
        Panel undoBar;
        readonly Timer undoTimer = new Timer { Interval = 6000 };
        public int Tab;
        UpdateInfo update;
        string status = "";
        bool busy;
        Field nameField;
        bool byVenues; // сводка по умолчанию группируется по участникам

        Meeting Meeting { get { return store.Current; } }

        public MainForm(Store store)
        {
            this.store = store;
            Text = "Кто кому должен";
            Font = Ui.Body;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); }
            catch (Exception) { }
            ClientSize = new Size(Math.Min(Ui.S(1000), Screen.PrimaryScreen.WorkingArea.Width - Ui.S(60)),
                Math.Min(Ui.S(760), Screen.PrimaryScreen.WorkingArea.Height - Ui.S(60)));
            MinimumSize = new Size(Ui.S(720), Ui.S(520));
            StartPosition = FormStartPosition.CenterScreen;
            undoTimer.Tick += (s, e) => HideUndo();
            Render();
            SystemEvents.UserPreferenceChanged += ThemeChanged;
            FormClosed += (s, e) => SystemEvents.UserPreferenceChanged -= ThemeChanged;
        }

        void ThemeChanged(object sender, UserPreferenceChangedEventArgs e)
        {
            if (store.Theme == ThemeMode.system && Palette.For(ThemeMode.system).Dark != colors.Dark)
                Later(() => { });
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            colors.TitleBar(this);
        }

        protected override async void OnShown(EventArgs e)
        {
            base.OnShown(e);
            scroller.Arrange();
            if (UpdateInfo.Current == 0) return;
            try
            {
                update = await UpdateInfo.Check();
                if (update == null) return;
                status = "Доступна сборка " + update.Build;
                Later(() => { });
            }
            catch (Exception) { }
        }

        void Later(Action change)
        {
            // Элемент, вызвавший изменение, нельзя уничтожать внутри его же события.
            Action run = () =>
            {
                change();
                Render();
            };
            if (IsHandleCreated) BeginInvoke(run); else run();
        }

        void Change(Action change)
        {
            Later(() =>
            {
                change();
                store.Changed();
            });
        }

        public void Render()
        {
            var scrolled = scroller == null || (int)scroller.Tag != Tab ? 0 : -scroller.AutoScrollPosition.Y;
            colors = Palette.For(store.Theme);
            BackColor = colors.Back;
            ForeColor = colors.Text;
            var locked = IsHandleCreated;
            if (locked) Ui.Redraw(this, false);
            if (IsHandleCreated) colors.TitleBar(this);
            SuspendLayout();
            var typed = nameField != null && !nameField.IsDisposed ? nameField.Box.Text : "";
            var typing = nameField != null && !nameField.IsDisposed && nameField.Box.Focused;
            Ui.Clear(this);
            undoBar = null;
            scroller = new Scroller(colors) { Tag = Tab };
            var content = scroller.Content;
            if (Tab == 0) Calculation(content, typed);
            else if (Tab == 1) HistoryList(content);
            else Settings(content);

            // Боковое меню в духе Fluent (NavigationView): значок и название, выбранный пункт с акцентной полоской.
            var pane = new Panel { Dock = DockStyle.Left, Width = Ui.S(220), BackColor = colors.Back };
            var names = new[] { "Расчёт", "История", update == null ? "Настройки" : "Настройки •" };
            var glyphs = new[] { "\uE8EF", "\uE81C", "\uE713" };
            for (var i = 0; i < names.Length; i++)
            {
                var tab = i;
                pane.Controls.Add(new Btn(colors, names[i], Look.Nav, () => Later(() => Tab = tab))
                {
                    Selected = Tab == i, Glyph = glyphs[i],
                    Bounds = new Rectangle(Ui.S(8), Ui.S(64) + i * Ui.S(44), Ui.S(204), Ui.S(40)),
                    AccessibleName = names[i],
                });
            }
            pane.Controls.Add(new Label
            {
                Text = "Кто кому должен", Font = Ui.Medium, ForeColor = colors.Text, BackColor = colors.Back,
                AutoSize = false, Bounds = new Rectangle(Ui.S(20), Ui.S(20), Ui.S(190), Ui.S(30)),
                TextAlign = ContentAlignment.MiddleLeft, UseMnemonic = false,
            });
            Controls.Add(scroller);
            Controls.Add(pane);
            ResumeLayout(true);
            scroller.Arrange();
            scroller.AutoScrollPosition = new Point(0, scrolled);
            if (typing) nameField.Box.Focus();
            if (locked) Ui.Redraw(this, true);
        }

        public void GroupByVenues()
        {
            byVenues = true;
            Render();
        }

        public void ScrollToEnd()
        {
            scroller.AutoScrollPosition = new Point(0, scroller.Content.Height);
        }

        Stack Card()
        {
            return new Stack { Fill = colors.Card, Padding = new Padding(Ui.S(18)) };
        }

        Text Heading(string text) { return new Text(text, Ui.Heading, colors.Text); }
        Text Body(string text) { return new Text(text, Ui.Body, colors.Text); }
        Text Muted(string text) { return new Text(text, Ui.Body, colors.Muted); }

        Line Amount(string label, int value, Font font)
        {
            var sum = Calc.Format(value);
            if (font != Ui.Body)
                return new Line(new Text(label, font, colors.Text), new Pill(sum, Ui.Medium, colors.Tint, colors.Text));
            var width = TextRenderer.MeasureText(sum, font).Width + Ui.S(8);
            var right = new Label
            {
                Text = sum, Font = font, ForeColor = colors.Text, AutoSize = false,
                TextAlign = ContentAlignment.TopRight, Size = new Size(width, TextRenderer.MeasureText(sum, font).Height + Ui.S(2)),
            };
            return new Line(new Text(label, font, colors.Text), right);
        }

        Wrap Buttons(params Btn[] buttons)
        {
            return new Wrap(buttons);
        }

        void Say(string text)
        {
            Msg.Say(this, colors, "Кто кому должен", text);
        }

        // ---- Расчёт ----

        void Calculation(Stack content, string typed)
        {
            var people = Meeting.People;
            var venues = Meeting.Venues;
            if (!Meeting.IsEmpty)
                content.Add(new Line(Heading(Meeting.Name),
                    new Btn(colors, "Переименовать", Look.Plain, Rename),
                    new Btn(colors, "Новый расчёт", Look.Plain, () => Later(() => store.Show(Meeting.Create())))));

            var card = Card();
            nameField = new Field(colors, "Имя", typed);
            nameField.Box.KeyDown += (s, e) =>
            {
                if (e.KeyCode != Keys.Enter) return;
                e.SuppressKeyPress = true;
                AddPerson();
            };
            card.Add(Heading("Участники"),
                new Line(nameField, new Btn(colors, "Добавить", Look.Filled, AddPerson)));
            if (people.Count > 0)
                card.Add(new Wrap(people.Select(p => (Control)new Pair(
                    new Btn(colors, p.Value, Look.Chip, () => RenamePerson(p.Key)) { AccessibleName = "Переименовать " + p.Value },
                    new Btn(colors, "×", Look.Plain, () => RemovePerson(p.Key))
                    {
                        AccessibleName = "Убрать " + p.Value, Size = new Size(Ui.S(30), Ui.S(34)),
                    }))), Muted("Нажмите на имя, чтобы изменить его."));
            var suggestions = store.Friends.Where(f => !Meeting.People.Values.Any(n =>
                string.Equals(n, f, StringComparison.CurrentCultureIgnoreCase))).ToList();
            if (suggestions.Count > 0)
                card.Add(Muted("Постоянные участники:"), new Wrap(suggestions.Select(f =>
                    (Control)new Btn(colors, "+ " + f, Look.Chip, () => AddNamed(f)))));
            content.Add(card, Heading("Заведения"));

            foreach (var v in venues)
            {
                var venue = v;
                var open = new Btn(colors, v.Name, Look.Card, () => OpenVenue(venue, null))
                {
                    Sub = "Платил(а): " + people[v.Payer], Height = Ui.S(64),
                };
                var delete = new Btn(colors, "Удалить", Look.Plain, () => DeleteVenue(venue));
                content.Add(new Line(open, new Pill(Calc.Format(v.Total), Ui.Medium, colors.Tint, colors.Text), delete));
            }
            var add = new Btn(colors, people.Count < 2 ? "Добавьте хотя бы двух участников" : "Добавить заведение",
                Look.Filled, () => OpenVenue(null, null)) { Enabled = people.Count >= 2 };
            content.Add(add);
            if (people.Count >= 2)
                content.Add(new Btn(colors, "Загрузить чек из файла", Look.Outlined, LoadReceipt),
                    Muted("JSON или HTML из приложения «Проверка чеков»"),
                    new Btn(colors, "Чек по QR-коду", Look.Outlined, LoadQr),
                    Muted("Вставьте текст из QR-кода чека (его читает любое приложение-сканер): возьмём сумму и дату"));
            if (venues.Count == 0) return;

            content.Add(Heading("Итог"));
            var total = Card();
            var transfers = Calc.SettleDirect(venues);
            if (transfers.Count == 0) total.Add(Body("Переводы не нужны"));
            foreach (var t in transfers)
            {
                var transfer = t;
                var done = Meeting.IsPaid(t);
                total.Add(new Line(
                    new Btn(colors, (done ? "✓ " : "") + people[t.From] + " → " + people[t.To], Look.Plain,
                        () => Change(() => Meeting.TogglePaid(transfer)))
                    {
                        AccessibleName = (done ? "Перевод сделан: " : "Отметить перевод сделанным: ") + people[t.From] + " → " + people[t.To],
                        Selected = done,
                    },
                    new Pill(Calc.Format(t.Amount), Ui.Medium, colors.Tint, colors.Text)));
            }
            if (transfers.Count > 0)
            {
                var left = transfers.Where(t => !Meeting.IsPaid(t)).Sum(t => t.Amount);
                total.Add(Muted(left == 0 ? "Все переводы сделаны" : "Осталось перевести: " + Calc.Format(left)
                    + "\nНажмите на перевод, чтобы отметить его сделанным."),
                    Buttons(new Btn(colors, "Копировать итог", Look.Outlined, () =>
                    {
                        Clipboard.SetText(Calc.ShareText(Meeting, store.MyName, store.Requisites));
                        Say("Итог скопирован: вставьте его в мессенджер");
                    })));
            }
            total.Add(new Panel { Height = Ui.S(1), BackColor = colors.Line }, Heading("Кто сколько потратил"));
            foreach (var p in people)
            {
                var paid = venues.Where(v => v.Payer == p.Key).Sum(v => v.Total);
                var share = venues.Sum(v =>
                {
                    int value;
                    Calc.Shares(v).TryGetValue(p.Key, out value);
                    return value;
                });
                total.Add(new Text(p.Value, Ui.Medium, colors.Text),
                    Muted("Заплатил(а) по чекам: " + Calc.Format(paid) + "\nПотратил(а) на себя: " + Calc.Format(share)));
            }
            content.Add(total, Heading("Сводка по позициям"));
            content.Add(new Wrap(new Control[]
            {
                new Btn(colors, "По участникам", Look.Chip, () => Later(() => byVenues = false)) { Selected = !byVenues },
                new Btn(colors, "По заведениям", Look.Chip, () => Later(() => byVenues = true)) { Selected = byVenues },
            }));
            if (!byVenues)
            {
                foreach (var p in people)
                {
                    var report = Calc.PersonReport(venues, p.Key);
                    var block = Card();
                    block.Add(Amount(p.Value, report.Sum(r => r.Total), Ui.Heading));
                    if (report.Count == 0) block.Add(Muted("Ничего не отмечено"));
                    foreach (var part in report)
                    {
                        block.Add(new Panel { Height = Ui.S(1), BackColor = colors.Line },
                            Amount(part.Venue, part.Total, Ui.Medium));
                        foreach (var line in part.Lines) block.Add(Amount(line.Item1, line.Item2, Ui.Body));
                    }
                    content.Add(block);
                }
                return;
            }

            foreach (var v in venues)
            {
                var block = Card();
                block.Add(Amount(v.Name + " · платил(а) " + people[v.Payer], v.Total, Ui.Heading));
                foreach (var p in people)
                {
                    var part = Calc.PersonReport(new[] { v }, p.Key).FirstOrDefault();
                    if (part == null) continue;
                    block.Add(new Panel { Height = Ui.S(1), BackColor = colors.Line },
                        Amount(p.Value, part.Total, Ui.Medium));
                    foreach (var line in part.Lines) block.Add(Amount(line.Item1, line.Item2, Ui.Body));
                }
                content.Add(block);
            }
        }

        string AskName(string title, string initial)
        {
            using (var dialog = new NameDialog(colors, title, initial))
                return dialog.ShowDialog(this) == DialogResult.OK ? dialog.Value.Trim() : null;
        }

        void Rename()
        {
            var title = AskName("Название расчёта", Meeting.Title);
            if (title != null) Change(() => Meeting.Title = Calc.Capitalize(title));
        }

        bool IsTaken(string name, int except = -1)
        {
            return Meeting.People.Any(p => p.Key != except && string.Equals(p.Value, name, StringComparison.CurrentCultureIgnoreCase));
        }

        void AddPerson()
        {
            var name = Calc.Capitalize(nameField.Box.Text.Trim());
            if (name.Length == 0) return;
            if (IsTaken(name)) { Say("Участник с таким именем уже есть"); return; }
            nameField.Box.Text = "";
            AddNamed(name);
        }

        void AddNamed(string raw)
        {
            var name = Calc.Capitalize(raw.Trim());
            if (name.Length == 0) return;
            if (IsTaken(name)) { Say("Участник с таким именем уже есть"); return; }
            store.RememberFriend(name);
            Change(() => Meeting.People[Meeting.NextId++] = name);
        }

        void RenamePerson(int id)
        {
            var name = Calc.Capitalize(AskName("Имя участника", Meeting.People[id]) ?? "");
            if (name.Length == 0) return;
            if (IsTaken(name, id)) { Say("Участник с таким именем уже есть"); return; }
            Change(() => Meeting.People[id] = name);
        }

        void RemovePerson(int id)
        {
            var used = Meeting.Venues.Any(v => v.Payer == id
                || (v.Mode == SplitMode.equal && v.Present.Contains(id))
                || (v.Mode == SplitMode.items && v.Items.Any(i => i.Eaters.Contains(id))));
            if (used) { Say("Сначала уберите этого человека из заведений"); return; }
            Change(() =>
            {
                Meeting.People.Remove(id);
                foreach (var v in Meeting.Venues)
                {
                    v.Present.Remove(id);
                    foreach (var item in v.Items) item.Eaters.Remove(id);
                }
            });
        }

        Venue NewVenue(string name)
        {
            var venue = new Venue(name, Meeting.People.Keys.First());
            venue.Present.UnionWith(Meeting.People.Keys);
            return venue;
        }

        /// Изменение заведения existing, добавление нового или чека receipt.
        void OpenVenue(Venue existing, Receipt receipt)
        {
            var edited = existing ?? NewVenue(receipt != null ? receipt.Place : "Заведение " + (Meeting.Venues.Count + 1));
            if (receipt != null)
            {
                edited.Mode = SplitMode.items;
                edited.Items = receipt.Items;
            }
            using (var dialog = new VenueDialog(colors, Meeting.People, edited, receipt != null,
                receipt == null ? 0 : receipt.Excess,
                Meeting.Venues.Where(x => x != existing).Sum(x => (long)x.Total)))
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                var result = dialog.Result;
                if (existing == null) Meeting.Venues.Add(result);
                else Meeting.Venues[Meeting.Venues.IndexOf(existing)] = result;
                store.Changed();
                Later(() => { });
            }
        }

        void LoadReceipt()
        {
            using (var picker = new OpenFileDialog { Filter = "Чек (JSON, HTML)|*.json;*.html;*.htm|Все файлы|*.*" })
            {
                if (picker.ShowDialog(this) != DialogResult.OK) return;
                List<Receipt> receipts;
                try
                {
                    if (new FileInfo(picker.FileName).Length > 5 * 1000 * 1000)
                        throw new ReceiptError("Файл слишком большой для чека");
                    receipts = Receipt.Parse(File.ReadAllText(picker.FileName, Encoding.UTF8));
                }
                catch (ReceiptError e) { Say(e.Message); return; }
                catch (Exception) { Say("Не удалось открыть файл"); return; }
                foreach (var receipt in receipts) OpenVenue(null, receipt);
            }
        }

        void LoadQr()
        {
            var text = AskName("Текст из QR-кода чека", Clipboard.ContainsText() ? Clipboard.GetText().Trim() : "");
            if (string.IsNullOrEmpty(text)) return;
            QrReceipt qr;
            try { qr = QrReceipt.Parse(text); }
            catch (ReceiptError e) { Say(e.Message); return; }
            var venue = NewVenue(qr.Place);
            venue.Amount = qr.Amount;
            using (var dialog = new VenueDialog(colors, Meeting.People, venue, true, 0,
                Meeting.Venues.Sum(x => (long)x.Total)))
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                Meeting.Venues.Add(dialog.Result);
                store.Changed();
                Later(() => { });
            }
        }

        void DeleteVenue(Venue venue)
        {
            var from = Meeting;
            var index = from.Venues.IndexOf(venue);
            Later(() =>
            {
                from.Venues.Remove(venue);
                store.Changed(from);
                BeginInvoke((Action)(() => ShowUndo(from, index, venue)));
            });
        }

        void ShowUndo(Meeting from, int index, Venue venue)
        {
            HideUndo();
            var bar = new Panel { Dock = DockStyle.Bottom, Height = Ui.S(54), BackColor = colors.Field };
            var button = new Btn(colors, "Отменить", Look.Plain, () => Later(() => store.RestoreVenue(from, index, venue)))
            {
                Dock = DockStyle.Right,
            };
            var label = new Label
            {
                Text = "«" + venue.Name + "» удалено", Dock = DockStyle.Fill, ForeColor = colors.Text,
                TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(Ui.S(16), 0, 0, 0), UseMnemonic = false,
            };
            bar.Controls.Add(label);
            bar.Controls.Add(button);
            Controls.Add(bar);
            bar.SendToBack();
            undoBar = bar;
            scroller.Arrange();
            undoTimer.Start();
        }

        void HideUndo()
        {
            undoTimer.Stop();
            if (undoBar == null) return;
            Controls.Remove(undoBar);
            undoBar.Dispose();
            undoBar = null;
        }

        // ---- История ----

        void HistoryList(Stack content)
        {
            content.Add(Heading("История"));
            if (store.History.Count == 0) content.Add(Muted("Здесь появятся ваши расчёты"));
            foreach (var m in store.History)
            {
                var meeting = m;
                var open = new Btn(colors, m.Name, Look.Card, () => Later(() =>
                {
                    store.Show(meeting);
                    Tab = 0;
                }))
                {
                    Sub = m.Date + " · сумма " + Calc.Format(m.Total) + "\n" + string.Join(", ", m.People.Values),
                    Height = Ui.S(80),
                };
                var delete = new Btn(colors, "Удалить", Look.Plain, () =>
                {
                    if (Msg.Ask(this, colors, "Удалить расчёт?", "«" + meeting.Name + "» нельзя будет восстановить.",
                            "Удалить", "Отмена"))
                        Later(() => store.Delete(meeting));
                });
                content.Add(new Line(open, delete));
            }
        }

        // ---- Настройки ----

        void Settings(Stack content)
        {
            content.Add(Heading("Настройки"));
            if (store.Backup != null)
            {
                var broken = Card();
                broken.Add(Body("Часть истории не прочиталась"),
                    Buttons(new Btn(colors, "Скопировать резервную копию", Look.Outlined, () =>
                    {
                        Clipboard.SetText(store.Backup);
                        Say("Копия в буфере обмена");
                    })));
                content.Add(broken);
            }
            var theme = Card();
            var modes = new[] { "Система", "Светлая", "Тёмная" };
            theme.Add(Heading("Тема"), new Wrap(modes.Select((title, i) =>
                (Control)new Btn(colors, title, Look.Chip, () => Later(() => store.SetTheme((ThemeMode)i)))
                {
                    Selected = (int)store.Theme == i,
                })));
            var mine = Card();
            var myName = new Field(colors, "Моё имя", store.MyName);
            var requisites = new Field(colors, "Телефон или карта для переводов", store.Requisites);
            mine.Add(Heading("Мои реквизиты"), myName, requisites,
                Muted("Добавляются в итог, который вы отправляете друзьям. Хранятся только на этом компьютере."),
                Buttons(new Btn(colors, "Сохранить", Look.Filled, () =>
                {
                    store.SetMyDetails(myName.Box.Text, requisites.Box.Text);
                    Say("Реквизиты сохранены");
                })));
            var friends = Card();
            friends.Add(Heading("Постоянные участники"));
            if (store.Friends.Count == 0) friends.Add(Muted("Список пополняется сам, когда вы добавляете участников в расчёт."));
            foreach (var f in store.Friends.ToList())
            {
                var friend = f;
                friends.Add(new Line(new Text(friend, Ui.Medium, colors.Text),
                    new Btn(colors, "Убрать", Look.Plain, () => Later(() => store.ForgetFriend(friend)))
                    { AccessibleName = "Убрать из списка: " + friend }));
            }
            var backup = Card();
            backup.Add(Heading("Резервная копия"),
                Muted("Вся история и список постоянных участников одним файлом: для переноса на другой компьютер или телефон."),
                Buttons(new Btn(colors, "Сохранить историю в файл", Look.Outlined, ExportHistory),
                    new Btn(colors, "Загрузить историю из файла", Look.Outlined, ImportHistory)));
            var card = Card();
            card.Add(Heading("Обновление"), Body("Установлена сборка " + UpdateInfo.Current));
            if (status.Length > 0) card.Add(Body(status));
            var button = update == null
                ? new Btn(colors, "Проверить обновления", Look.Filled, CheckUpdate) { Enabled = !busy }
                : new Btn(colors, "Установить обновление", Look.Filled, Install) { Enabled = !busy };
            card.Add(Buttons(button));
            content.Add(mine, friends, backup, theme, card);
        }

        void ExportHistory()
        {
            using (var dialog = new SaveFileDialog { FileName = "splitbill-history.json", Filter = "Копия истории (*.json)|*.json" })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    File.WriteAllText(dialog.FileName, store.ExportJson(), new UTF8Encoding(false));
                    Say("История сохранена в файл");
                }
                catch (Exception) { Say("Не удалось сохранить файл"); }
            }
        }

        void ImportHistory()
        {
            using (var dialog = new OpenFileDialog { Filter = "Копия истории (*.json)|*.json|Все файлы|*.*" })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    if (new FileInfo(dialog.FileName).Length > 20000000) throw new FormatException("large");
                    var added = store.ImportJson(File.ReadAllText(dialog.FileName, Encoding.UTF8));
                    Later(() => { });
                    Say(added == 0 ? "Новых расчётов в файле нет" : "Добавлено расчётов: " + added);
                }
                catch (Exception) { Say("Не удалось прочитать файл: это не копия истории «Кто кому должен»"); }
            }
        }

        async void Install()
        {
            var found = update;
            Later(() =>
            {
                busy = true;
                status = "Скачиваю…";
            });
            try
            {
                var zip = await found.Download(percent => BeginInvoke((Action)(() =>
                {
                    status = "Скачиваю: " + percent + "%";
                    Later(() => { });
                })));
                UpdateInfo.Apply(zip, Application.ExecutablePath);
                Close(); // скрытый скрипт заменит файл и снова запустит программу
            }
            catch (ApplicationException e)
            {
                status = e.Message;
                busy = false;
                Later(() => { });
            }
            catch (Exception)
            {
                status = "Не удалось установить обновление";
                busy = false;
                Later(() => { });
            }
        }

        async void CheckUpdate()
        {
            Later(() =>
            {
                busy = true;
                status = "Проверяю…";
            });
            try
            {
                update = await UpdateInfo.Check();
                status = update == null ? "У вас последняя версия" : "Доступна сборка " + update.Build;
            }
            catch (ApplicationException e) { status = e.Message; }
            catch (Exception) { status = "Не удалось проверить обновления"; }
            busy = false;
            if (!IsDisposed) Later(() => { });
        }
    }
}
