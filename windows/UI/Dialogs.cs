// Диалоги: имя, позиция чека, заведение.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace SplitBill
{
    public class Dialog : Form
    {
        protected readonly Palette Colors;

        protected Dialog(Palette colors, string title, int width, int height)
        {
            Colors = colors;
            Text = title;
            Font = Ui.Body;
            BackColor = colors.Back;
            ForeColor = colors.Text;
            ShowIcon = false;
            ShowInTaskbar = false;
            MinimizeBox = false;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterParent;
            var screen = Screen.PrimaryScreen.WorkingArea;
            ClientSize = new Size(Math.Min(Ui.S(width), screen.Width - Ui.S(40)),
                Math.Min(Ui.S(height), screen.Height - Ui.S(80)));
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Colors.TitleBar(this);
        }

        /// Ряд кнопок внизу окна.
        protected Panel Buttons(params Btn[] buttons)
        {
            var bar = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom, FlowDirection = FlowDirection.RightToLeft,
                Height = Ui.S(62), Padding = new Padding(Ui.S(10)), BackColor = Colors.Back,
            };
            bar.Controls.AddRange(buttons.Reverse().ToArray());
            return bar;
        }
    }

    /// Окно с вопросом или сообщением в цветах приложения (вместо системного MessageBox).
    public class MessageDialog : Dialog
    {
        public MessageDialog(Palette colors, string title, string text, string yes, string no)
            : base(colors, title, 420, 160)
        {
            FormBorderStyle = FormBorderStyle.FixedDialog;
            var width = Ui.S(420) - Ui.S(40);
            var height = TextRenderer.MeasureText(text, Ui.Body, new Size(width, int.MaxValue),
                TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height;
            ClientSize = new Size(Ui.S(420), height + Ui.S(40) + Ui.S(62));
            Controls.Add(new Label
            {
                Text = text, Font = Ui.Body, ForeColor = colors.Text, BackColor = colors.Back, UseMnemonic = false,
                Bounds = new Rectangle(Ui.S(20), Ui.S(20), width, height + Ui.S(4)),
            });
            var ok = new Btn(colors, yes, Look.Filled, null) { DialogResult = DialogResult.OK };
            var buttons = new List<Btn>();
            if (no != null)
            {
                var cancel = new Btn(colors, no, Look.Outlined, null) { DialogResult = DialogResult.Cancel };
                buttons.Add(cancel);
                CancelButton = cancel;
            }
            buttons.Add(ok);
            Controls.Add(Buttons(buttons.ToArray()));
            AcceptButton = ok;
        }
    }

    public static class Msg
    {
        public static bool Ask(IWin32Window owner, Palette colors, string title, string text, string yes, string no)
        {
            using (var dialog = new MessageDialog(colors, title, text, yes, no))
                return dialog.ShowDialog(owner) == DialogResult.OK;
        }

        public static void Say(IWin32Window owner, Palette colors, string title, string text)
        {
            using (var dialog = new MessageDialog(colors, title, text, "OK", null))
                dialog.ShowDialog(owner);
        }
    }

    public class NameDialog : Dialog
    {
        readonly Field field;

        public string Value { get { return field.Box.Text; } }

        public NameDialog(Palette colors, string title, string initial) : base(colors, title, 380, 140)
        {
            FormBorderStyle = FormBorderStyle.FixedDialog;
            field = new Field(colors, title, initial);
            field.Arrange(ClientSize.Width - Ui.S(32));
            field.Location = new Point(Ui.S(16), Ui.S(14));
            var save = new Btn(colors, "Сохранить", Look.Filled, null) { DialogResult = DialogResult.OK };
            var cancel = new Btn(colors, "Отмена", Look.Plain, null) { DialogResult = DialogResult.Cancel };
            Controls.Add(field);
            Controls.Add(Buttons(cancel, save));
            AcceptButton = save;
            CancelButton = cancel;
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            field.Box.Focus();
            field.Box.SelectAll();
        }
    }

    public class ItemDialog : Dialog
    {
        readonly Field name, price;
        public Item Result;

        public ItemDialog(Palette colors, Item initial) : base(colors, "Позиция чека", 380, 240)
        {
            FormBorderStyle = FormBorderStyle.FixedDialog;
            name = new Field(colors, "Название", initial == null ? "" : initial.Name);
            price = new Field(colors, "Цена", initial == null ? "" : Calc.FormatPlain(initial.Price));
            var error = new Label
            {
                ForeColor = colors.Error, AutoSize = true, Font = Ui.Small,
                Location = new Point(Ui.S(16), Ui.S(140)),
            };
            var width = ClientSize.Width - Ui.S(32);
            name.Arrange(width);
            price.Arrange(width);
            name.Location = new Point(Ui.S(16), Ui.S(14));
            price.Location = new Point(Ui.S(16), name.Bottom + Ui.S(10));
            var save = new Btn(colors, initial == null ? "Добавить" : "Сохранить", Look.Filled, () =>
            {
                var value = Calc.ParseAmount(price.Box.Text);
                if (value == null)
                {
                    error.Text = "Введите число больше нуля";
                    return;
                }
                var title = Calc.Capitalize(name.Box.Text.Trim());
                Result = new Item(title.Length == 0 ? "Позиция" : title, value.Value,
                    initial == null ? null : initial.Eaters);
                DialogResult = DialogResult.OK;
            });
            var cancel = new Btn(colors, "Отмена", Look.Plain, null) { DialogResult = DialogResult.Cancel };
            Controls.Add(name);
            Controls.Add(price);
            Controls.Add(error);
            Controls.Add(Buttons(cancel, save));
            AcceptButton = save;
            CancelButton = cancel;
        }
    }

    public class VenueDialog : Dialog
    {
        readonly IDictionary<int, string> people;
        readonly bool imported;
        readonly int excess;
        readonly long others;
        readonly Venue venue; // копия: отмена ничего не меняет
        readonly Scroller scroller;
        readonly string initial;
        Field name, amount;
        Dropdown payer;
        string amountText, totalText = "";
        int? pct;
        static readonly int[] Tips = { 5, 10, 15 };
        bool saved;
        public Venue Result;

        public VenueDialog(Palette colors, IDictionary<int, string> people, Venue source,
            bool imported = false, int excess = 0, long others = 0) : base(colors, "Заведение", 540, 700)
        {
            this.people = people;
            this.imported = imported;
            this.excess = excess;
            this.others = others;
            venue = source.Copy();
            amountText = venue.Amount == 0 ? "" : Calc.FormatPlain(venue.Amount);
            pct = venue.Adjust == 0 ? null : TipPercent(venue.Base, venue.Adjust);
            if (venue.Adjust != 0 && pct == null) totalText = Calc.FormatPlain(venue.Total);
            initial = Snapshot();
            MinimumSize = new Size(Ui.S(420), Ui.S(420));
            scroller = new Scroller(colors);
            var save = new Btn(colors, "Сохранить", Look.Filled, Save);
            var cancel = new Btn(colors, "Отмена", Look.Plain, Close);
            Controls.Add(scroller);
            Controls.Add(Buttons(cancel, save));
            AcceptButton = save;
            CancelButton = cancel;
            Render();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            scroller.Arrange();
        }

        static int TipOf(int basis, int percent) { return (int)(((long)basis * percent + 50) / 100); }

        static int? TipPercent(int basis, int adjust)
        {
            foreach (var p in Tips) if (TipOf(basis, p) == adjust) return p;
            return null;
        }

        /// Сумма до чаевых и скидок: по позициям или введённая сумма чека.
        int? BaseNow()
        {
            if (venue.Items.Count > 0) return Calc.ItemsTotal(venue.Items);
            return venue.Mode == SplitMode.equal ? Calc.ParseAmount(amountText) : null;
        }

        int AdjustNow()
        {
            var basis = BaseNow();
            if (basis == null) return 0;
            if (pct != null) return TipOf(basis.Value, pct.Value);
            var typed = Calc.ParseAmount(totalText);
            return typed == null ? 0 : typed.Value - basis.Value;
        }

        /// Всё введённое одной строкой, чтобы заметить изменения.
        string Snapshot()
        {
            var parts = new List<string>
            {
                venue.Name, amountText, totalText, pct.ToString(), venue.Payer.ToString(), venue.Mode.ToString(),
                string.Join(",", venue.Present.OrderBy(i => i)),
            };
            parts.AddRange(venue.Items.Select(i =>
                i.Name + ":" + i.Price + ":" + string.Join(",", i.Eaters.OrderBy(x => x))));
            return string.Join("\n", parts);
        }

        Control Chips(HashSet<int> selected)
        {
            return new Wrap(people.Select(p =>
            {
                var chip = new Btn(Colors, "✓ " + p.Value, Look.Chip, null);
                Action paint = () =>
                {
                    chip.Selected = selected.Contains(p.Key);
                    chip.Text = chip.Selected ? "✓ " + p.Value : p.Value;
                    chip.AccessibleName = p.Value + (chip.Selected ? ", отмечен" : ", не отмечен");
                    chip.Invalidate();
                };
                paint();
                chip.Click += (s, e) =>
                {
                    if (!selected.Remove(p.Key)) selected.Add(p.Key);
                    paint();
                };
                return (Control)chip;
            }));
        }

        void Later(Action change)
        {
            // Элемент, вызвавший изменение, нельзя уничтожать внутри его же события.
            BeginInvoke((Action)(() =>
            {
                change();
                Render();
            }));
        }

        void Render()
        {
            var content = scroller.Content;
            content.SuspendLayout();
            Ui.Clear(content);

            name = new Field(Colors, "Название", venue.Name);
            name.Box.TextChanged += (s, e) => venue.Name = name.Box.Text;
            var ids = people.Keys.ToList();
            payer = new Dropdown(Colors, "Кто платил по чеку", ids.Select(id => people[id]).ToList(),
                Math.Max(0, ids.IndexOf(venue.Payer)));
            payer.Changed += index => venue.Payer = ids[index];

            var equal = new Btn(Colors, "Поровну", Look.Chip, () => Later(() =>
            {
                venue.Mode = SplitMode.equal;
                // Из чека с позициями сумма известна: подставляем её.
                if (Calc.ParseAmount(amountText) == null && venue.Items.Count > 0)
                    amountText = Calc.FormatPlain(Calc.ItemsTotal(venue.Items));
            }));
            var byItems = new Btn(Colors, "По позициям", Look.Chip, () => Later(() => venue.Mode = SplitMode.items));
            equal.Selected = venue.Mode == SplitMode.equal;
            byItems.Selected = !equal.Selected;

            content.Add(name, new Text("Кто платил по чеку", Ui.Small, Colors.Muted), payer,
                new Wrap(new Control[] { equal, byItems }));

            if (venue.Mode == SplitMode.equal)
            {
                if (venue.Items.Count > 0)
                {
                    content.Add(new Line(new Text("Сумма чека", Ui.Medium, Colors.Text),
                            new Pill(Calc.Format(Calc.ItemsTotal(venue.Items)), Ui.Medium, Colors.Tint, Colors.Text)),
                        new Text("Взята из позиций чека и не меняется. Чтобы изменить, поправьте позиции.", Ui.Body, Colors.Muted));
                }
                else
                {
                    amount = new Field(Colors, "Сумма чека", amountText);
                    amount.Box.TextChanged += (s, e) => amountText = amount.Box.Text;
                    content.Add(amount);
                }
                content.Add(new Text("Кто присутствовал", Ui.Body, Colors.Text), Chips(venue.Present));
            }
            else
            {
                if (venue.Items.Count > 0)
                {
                    content.Add(new Line(new Text("Всего по позициям", Ui.Medium, Colors.Text),
                        new Pill(Calc.Format(Calc.ItemsTotal(venue.Items)), Ui.Medium, Colors.Tint, Colors.Text)));
                    if (excess > 0)
                        content.Add(new Text("Это на " + Calc.Format(excess) + " больше итога чека, проверьте цены.",
                            Ui.Body, Colors.Error));
                    var all = venue.Items.All(i => i.Eaters.Count == people.Count);
                    content.Add(new Wrap(new Control[]
                    {
                        new Btn(Colors, all ? "Снять все отметки" : "Отметить всех во всех позициях", Look.Plain,
                            () => Later(() =>
                            {
                                var mark = !venue.Items.All(i => i.Eaters.Count == people.Count);
                                foreach (var i in venue.Items)
                                {
                                    i.Eaters.Clear();
                                    if (mark) i.Eaters.UnionWith(people.Keys);
                                }
                            })),
                    }));
                }
                foreach (var item in venue.Items)
                {
                    var current = item;
                    var card = new Stack { Fill = Colors.Card, Padding = new Padding(Ui.S(14)) };
                    card.Add(
                        new Line(new Text(item.Name + ": " + Calc.Format(item.Price), Ui.Medium, Colors.Text),
                            new Btn(Colors, "Изменить", Look.Plain, () => EditItem(current)),
                            new Btn(Colors, "Удалить", Look.Plain, () => Later(() => venue.Items.Remove(current)))),
                        Chips(item.Eaters));
                    content.Add(card);
                }
                content.Add(new Wrap(new Control[]
                {
                    new Btn(Colors, "Добавить позицию", Look.Outlined, () => EditItem(null)),
                }));
            }
            AddTips(content);
            content.ResumeLayout(false);
            scroller.Arrange();
        }

        void AddTips(Stack content)
        {
            var card = new Stack { Fill = Colors.Card, Padding = new Padding(Ui.S(14)) };
            var chips = new List<Control>
            {
                new Btn(Colors, "Без чаевых", Look.Chip, () => Later(() => { pct = null; totalText = ""; }))
                    { Selected = pct == null && totalText.Trim().Length == 0 },
            };
            foreach (var p in Tips)
            {
                var percent = p;
                chips.Add(new Btn(Colors, percent + "%", Look.Chip, () => Later(() => { pct = percent; totalText = ""; }))
                    { Selected = pct == percent });
            }
            var total = new Field(Colors, "Итог по чеку, если отличается", totalText);
            total.Box.TextChanged += (s, e) => { totalText = total.Box.Text; pct = null; };
            var adjust = AdjustNow();
            string note;
            if (BaseNow() == null || adjust == 0)
                note = "Если в чеке есть чаевые, скидка или округление, укажите итог: разница разделится между участниками.";
            else if (adjust > 0) note = "Чаевые и разница: +" + Calc.Format(adjust) + ". Делятся пропорционально долям.";
            else note = "Скидка: " + Calc.Format(-adjust) + ". Делится пропорционально долям.";
            card.Add(new Text("Чаевые и итог по чеку", Ui.Medium, Colors.Text), new Wrap(chips), total,
                new Text(note, Ui.Small, Colors.Muted));
            content.Add(card);
        }

        void EditItem(Item current)
        {
            using (var dialog = new ItemDialog(Colors, current))
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                Later(() =>
                {
                    if (current == null) venue.Items.Add(dialog.Result);
                    else venue.Items[venue.Items.IndexOf(current)] = dialog.Result;
                });
            }
        }

        void Warn(string text)
        {
            Msg.Say(this, Colors, "Заведение", text);
        }

        void Save()
        {
            // Если есть позиции (например, из чека), сумма чека равна их итогу и не меняется.
            long? total = venue.Items.Count > 0 ? venue.Items.Sum(i => (long)i.Price) : (long?)Calc.ParseAmount(amountText);
            var equal = venue.Mode == SplitMode.equal;
            if (equal && total == null) { Warn("Введите сумму чека"); return; }
            if (totalText.Trim().Length > 0 && pct == null && Calc.ParseAmount(totalText) == null)
            {
                Warn("Итог по чеку: введите число больше нуля");
                return;
            }
            var adjust = AdjustNow();
            if (total != null && total.Value + adjust <= 0) { Warn("Итог по чеку должен быть больше нуля"); return; }
            if (others + (total ?? 0) + adjust > Calc.MaxTotal)
            {
                Warn("Сумма всего расчёта не может быть больше 10\u00A0000\u00A0000\u00A0₽");
                return;
            }
            if (equal && venue.Present.Count == 0) { Warn("Отметьте, кто присутствовал"); return; }
            if (!equal && venue.Items.Count == 0) { Warn("Добавьте хотя бы одну позицию"); return; }
            if (!equal && venue.Items.Any(i => i.Eaters.Count == 0))
            {
                Warn("У каждой позиции отметьте хотя бы одного человека");
                return;
            }
            var title = Calc.Capitalize(venue.Name.Trim());
            venue.Name = title.Length == 0 ? "Заведение" : title;
            venue.Amount = (int)(total ?? 0);
            venue.Adjust = adjust;
            Result = venue;
            saved = true;
            DialogResult = DialogResult.OK;
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!saved && Visible && (imported || Snapshot() != initial))
            {
                var question = imported ? "Чек не будет добавлен в расчёт." : "Изменения в этом заведении пропадут.";
                if (!Msg.Ask(this, Colors, "Выйти без сохранения?", question, "Выйти", "Остаться"))
                    e.Cancel = true;
            }
            base.OnFormClosing(e);
        }
    }
}
