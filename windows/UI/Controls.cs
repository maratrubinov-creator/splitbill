// Простые элементы интерфейса. Рисуются средствами GDI+, на процессоре.
using System;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace SplitBill
{
    public static class Ui
    {
        static float scale;

        public static int S(int value)
        {
            if (scale == 0)
                using (var g = Graphics.FromHwnd(IntPtr.Zero)) scale = g.DpiX / 96f;
            return (int)Math.Round(value * scale);
        }

        static readonly System.Drawing.Text.InstalledFontCollection installed = new System.Drawing.Text.InstalledFontCollection();

        static bool Has(string family)
        {
            return installed.Families.Any(f => f.Name == family);
        }

        // Шрифты Fluent: Segoe UI Variable в Windows 11, Segoe UI в Windows 10.
        static readonly string Family = Has("Segoe UI Variable Text") ? "Segoe UI Variable Text" : "Segoe UI";
        public static readonly Font Body = new Font(Family, 10f);
        public static readonly Font Small = new Font(Family, 9f);
        public static readonly Font Medium = new Font(Has("Segoe UI Semibold") ? "Segoe UI Semibold" : Family, 10f);
        public static readonly Font Heading = new Font(Has("Segoe UI Semibold") ? "Segoe UI Semibold" : Family, 14f);

        /// Значки: Segoe Fluent Icons (Windows 11) или Segoe MDL2 Assets (Windows 10).
        public static readonly string IconFamily = Has("Segoe Fluent Icons") ? "Segoe Fluent Icons"
            : Has("Segoe MDL2 Assets") ? "Segoe MDL2 Assets" : null;
        public static readonly Font Icons = IconFamily == null ? null : new Font(IconFamily, 12f);

        public static GraphicsPath Round(Rectangle r, int radius)
        {
            var path = new GraphicsPath();
            var d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
            if (d <= 0) { path.AddRectangle(r); return path; }
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        [DllImport("user32.dll")]
        static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);

        /// Пока перерисовка выключена, окно не показывает промежуточные состояния: нет мерцания.
        public static void Redraw(Control control, bool on)
        {
            SendMessage(control.Handle, 0x000B, on ? (IntPtr)1 : IntPtr.Zero, IntPtr.Zero);
            if (!on) return;
            control.Invalidate(true);
            control.Update();
        }

        public static void Clear(Control control)
        {
            var old = control.Controls.Cast<Control>().ToList();
            control.Controls.Clear();
            foreach (var c in old) c.Dispose();
        }
    }

    /// Элемент, который сам раскладывает содержимое под заданную ширину.
    public interface IArrange
    {
        int Arrange(int width);
    }

    /// Элементы друг под другом. С цветом Fill выглядит как карточка.
    public class Stack : Panel, IArrange
    {
        public int Gap = Ui.S(8);
        Color? fill;
        /// Цвет карточки: его наследуют и вложенные подписи.
        public Color? Fill
        {
            get { return fill; }
            set
            {
                fill = value;
                if (value != null) BackColor = value.Value;
            }
        }

        public Stack() { DoubleBuffered = true; }

        public Stack Add(params Control[] children)
        {
            Controls.AddRange(children);
            return this;
        }

        public int Arrange(int width)
        {
            var inner = Math.Max(1, width - Padding.Horizontal);
            var y = Padding.Top;
            var first = true;
            foreach (Control child in Controls)
            {
                if (!first) y += Gap;
                first = false;
                var arrange = child as IArrange;
                var height = arrange != null ? arrange.Arrange(inner) : child.Height;
                child.SetBounds(Padding.Left, y, inner, height);
                y += height;
            }
            var total = y + Padding.Bottom;
            Size = new Size(width, total);
            Invalidate();
            return total;
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            if (fill == null)
            {
                base.OnPaintBackground(e);
                return;
            }
            e.Graphics.Clear(Parent == null ? fill.Value : Parent.BackColor);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = Ui.Round(new Rectangle(0, 0, Width - 1, Height - 1), Ui.S(8)))
            using (var brush = new SolidBrush(fill.Value))
            using (var pen = new Pen(Palette.Mix(fill.Value, fill.Value.GetBrightness() > 0.5f ? Color.Black : Color.White, 0.09f)))
            {
                e.Graphics.FillPath(brush, path);
                e.Graphics.DrawPath(pen, path);
            }
        }
    }

    /// Текст с переносом строк.
    public class Text : Label, IArrange
    {
        public Text(string text, Font font, Color color)
        {
            AutoSize = false;
            UseMnemonic = false;
            Font = font;
            ForeColor = color;
            base.Text = text;
        }

        public int Arrange(int width)
        {
            var size = TextRenderer.MeasureText(base.Text, Font, new Size(width, int.MaxValue),
                TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
            return size.Height + Ui.S(2);
        }
    }

    /// Сумма на скруглённом фоне.
    public class Pill : Control
    {
        readonly Color fill;
        readonly Color ink;

        public Pill(string text, Font font, Color fill, Color ink)
        {
            this.fill = fill;
            this.ink = ink;
            Font = font;
            Text = text;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            var size = TextRenderer.MeasureText(text, font, Size.Empty, TextFormatFlags.NoPadding);
            Size = new Size(size.Width + Ui.S(20), size.Height + Ui.S(8));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent == null ? fill : Parent.BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = Ui.Round(new Rectangle(0, 0, Width - 1, Height - 1), Ui.S(6)))
            using (var brush = new SolidBrush(fill))
                g.FillPath(brush, path);
            TextRenderer.DrawText(g, Text, Font, new Rectangle(0, 0, Width, Height), ink,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }
    }

    /// Подпись слева, элементы справа.
    public class Line : Panel, IArrange
    {
        readonly Control main;
        readonly Control[] right;

        public Line(Control main, params Control[] right)
        {
            this.main = main;
            this.right = right;
            Controls.Add(main);
            Controls.AddRange(right);
        }

        public int Arrange(int width)
        {
            var gap = Ui.S(8);
            var used = right.Sum(c => c.Width) + gap * right.Length;
            var mainWidth = Math.Max(1, width - used);
            var arrange = main as IArrange;
            var mainHeight = arrange != null ? arrange.Arrange(mainWidth) : main.Height;
            var height = right.Aggregate(mainHeight, (h, c) => Math.Max(h, c.Height));
            main.SetBounds(0, (height - mainHeight) / 2, mainWidth, mainHeight);
            var x = mainWidth + gap;
            foreach (var c in right)
            {
                c.SetBounds(x, (height - c.Height) / 2, c.Width, c.Height);
                x += c.Width + gap;
            }
            Size = new Size(width, height);
            return height;
        }
    }

    /// Элементы в строку с переносом.
    public class Wrap : Panel, IArrange
    {
        public Wrap(IEnumerable<Control> children)
        {
            Controls.AddRange(children.ToArray());
        }

        public int Arrange(int width)
        {
            int x = 0, y = 0, row = 0, gap = Ui.S(8);
            foreach (Control c in Controls)
            {
                if (x > 0 && x + c.Width > width)
                {
                    x = 0;
                    y += row + gap;
                    row = 0;
                }
                c.Location = new Point(x, y);
                x += c.Width + gap;
                row = Math.Max(row, c.Height);
            }
            Size = new Size(width, y + row);
            return y + row;
        }
    }

    /// Имя участника и крестик рядом.
    public class Pair : Panel
    {
        public Pair(Control first, Control second)
        {
            first.Location = Point.Empty;
            second.Location = new Point(first.Width, 0);
            Controls.Add(first);
            Controls.Add(second);
            Size = new Size(first.Width + second.Width, Math.Max(first.Height, second.Height));
        }
    }

    /// Выпадающий список в стиле остальных полей. Выбор — через меню с такими же цветами.
    public class Dropdown : Control
    {
        readonly Palette colors;
        readonly IList<string> items;
        bool hover;
        public int Index;
        public event Action<int> Changed;

        public Dropdown(Palette colors, string label, IList<string> items, int index)
        {
            this.colors = colors;
            this.items = items;
            Index = index;
            AccessibleName = label;
            Font = Ui.Body;
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            Height = Ui.S(38);
            Click += (s, e) => Open();
        }

        void Open()
        {
            var menu = new ContextMenuStrip
            {
                Renderer = new ToolStripProfessionalRenderer(new MenuColors(colors)) { RoundedEdges = false },
                Font = Ui.Body, ShowImageMargin = false, BackColor = colors.Card, ForeColor = colors.Text,
                MinimumSize = new Size(Width, 0),
            };
            for (var i = 0; i < items.Count; i++)
            {
                var index = i;
                var item = new ToolStripMenuItem(items[i]) { ForeColor = colors.Text, Checked = i == Index, Padding = new Padding(Ui.S(6)) };
                item.Click += (s, e) =>
                {
                    Index = index;
                    Invalidate();
                    if (Changed != null) Changed(index);
                };
                menu.Items.Add(item);
            }
            menu.Show(this, new Point(0, Height));
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hover = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = false; Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent == null ? colors.Back : Parent.BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = Ui.Round(new Rectangle(0, 0, Width - 1, Height - 1), Ui.S(4)))
            using (var brush = new SolidBrush(hover ? colors.Selected : colors.Card))
            using (var pen = new Pen(colors.Line))
            {
                g.FillPath(brush, path);
                g.DrawPath(pen, path);
            }
            TextRenderer.DrawText(g, Index >= 0 && Index < items.Count ? items[Index] : "", Font,
                new Rectangle(Ui.S(12), 0, Width - Ui.S(44), Height), colors.Text,
                TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            if (Ui.Icons != null)
                TextRenderer.DrawText(g, "\uE70D", new Font(Ui.IconFamily, 9f), new Rectangle(Width - Ui.S(32), 0, Ui.S(24), Height),
                    colors.Muted, TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPadding);
            else
                TextRenderer.DrawText(g, "▾", Font, new Rectangle(Width - Ui.S(32), 0, Ui.S(24), Height),
                    colors.Muted, TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter);
        }
    }

    /// Цвета выпадающих меню под палитру приложения.
    public class MenuColors : ProfessionalColorTable
    {
        readonly Palette colors;
        public MenuColors(Palette colors) { this.colors = colors; UseSystemColors = false; }
        public override Color ToolStripDropDownBackground { get { return colors.Card; } }
        public override Color MenuBorder { get { return colors.Line; } }
        public override Color MenuItemBorder { get { return colors.Selected; } }
        public override Color MenuItemSelected { get { return colors.Selected; } }
        public override Color MenuItemSelectedGradientBegin { get { return colors.Selected; } }
        public override Color MenuItemSelectedGradientEnd { get { return colors.Selected; } }
        public override Color ImageMarginGradientBegin { get { return colors.Card; } }
        public override Color ImageMarginGradientMiddle { get { return colors.Card; } }
        public override Color ImageMarginGradientEnd { get { return colors.Card; } }
        public override Color CheckBackground { get { return colors.Tint; } }
        public override Color CheckSelectedBackground { get { return colors.Tint; } }
    }

    public enum Look { Filled, Outlined, Plain, Chip, Card, Nav }

    public class Btn : Button
    {
        readonly Palette colors;
        readonly Look look;
        bool hover;
        public bool Selected;
        /// Вторая, приглушённая строка (для карточек).
        public string Sub;
        /// Значок из шрифта Segoe Fluent Icons (для пунктов меню).
        public string Glyph;

        public Btn(Palette colors, string text, Look look, Action click)
        {
            this.colors = colors;
            this.look = look;
            Text = text;
            UseMnemonic = false;
            Font = look == Look.Card ? Ui.Body : look == Look.Nav ? Ui.Body : Ui.Medium;
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            var width = TextRenderer.MeasureText(text, Font, Size.Empty, TextFormatFlags.NoPrefix).Width;
            Size = new Size(width + Ui.S(look == Look.Chip ? 24 : 32), Ui.S(look == Look.Chip ? 32 : 36));
            if (click != null) Click += (s, e) => click();
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            hover = true;
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            hover = false;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent == null ? colors.Back : Parent.BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = new Rectangle(0, 0, Width - 1, Height - 1);
            var radius = look == Look.Card ? Ui.S(8) : Ui.S(4);
            var hot = hover && Enabled;
            var fill = Color.Transparent;
            var text = colors.Text;
            var border = Color.Transparent;
            switch (look)
            {
                case Look.Filled:
                    fill = hot ? Palette.Mix(colors.Accent, colors.Dark ? Color.White : Color.Black, 0.1f) : colors.Accent;
                    text = colors.OnAccent;
                    break;
                case Look.Outlined:
                    fill = hot ? colors.Selected : colors.Card;
                    border = colors.Line;
                    break;
                case Look.Plain:
                    fill = hot ? colors.Selected : Color.Transparent;
                    text = colors.Accent;
                    break;
                case Look.Chip:
                    fill = Selected ? (hot ? Palette.Mix(colors.Accent, colors.Dark ? Color.White : Color.Black, 0.1f) : colors.Accent)
                        : hot ? colors.Selected : colors.Card;
                    text = Selected ? colors.OnAccent : colors.Text;
                    border = Selected ? Color.Transparent : colors.Line;
                    break;
                case Look.Card:
                    fill = hot ? Palette.Mix(colors.Card, colors.Selected, 0.6f) : colors.Card;
                    border = Palette.Mix(colors.Card, colors.Dark ? Color.White : Color.Black, 0.09f);
                    break;
                case Look.Nav:
                    fill = Selected ? colors.Selected : hot ? Palette.Mix(colors.Back, colors.Selected, 0.55f) : Color.Transparent;
                    break;
            }
            if (!Enabled)
            {
                fill = colors.Selected;
                text = colors.Muted;
                border = Color.Transparent;
            }
            using (var path = Ui.Round(r, radius))
            {
                if (fill != Color.Transparent)
                    using (var brush = new SolidBrush(fill)) g.FillPath(brush, path);
                if (border != Color.Transparent)
                    using (var pen = new Pen(border)) g.DrawPath(pen, path);
                if (Focused && ShowFocusCues)
                    using (var pen = new Pen(colors.Text, Ui.S(2))) g.DrawPath(pen, path);
            }
            if (look == Look.Card)
            {
                const TextFormatFlags flags = TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
                var line = Ui.S(24);
                TextRenderer.DrawText(g, Text, Ui.Medium,
                    new Rectangle(Ui.S(16), Ui.S(10), Width - Ui.S(32), line), text, flags);
                if (Sub != null)
                    TextRenderer.DrawText(g, Sub, Ui.Small,
                        new Rectangle(Ui.S(16), Ui.S(12) + line, Width - Ui.S(32), Height - line - Ui.S(16)),
                        colors.Muted, flags);
                return;
            }
            if (look == Look.Nav)
            {
                if (Selected)
                    using (var path = Ui.Round(new Rectangle(0, (Height - Ui.S(16)) / 2, Ui.S(3), Ui.S(16)), Ui.S(2)))
                    using (var brush = new SolidBrush(colors.Accent))
                        g.FillPath(brush, path);
                var left = Ui.S(16);
                if (Glyph != null && Ui.Icons != null)
                {
                    TextRenderer.DrawText(g, Glyph, Ui.Icons, new Rectangle(left, 0, Ui.S(24), Height),
                        Selected ? colors.Accent : colors.Text,
                        TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
                    left += Ui.S(32);
                }
                TextRenderer.DrawText(g, Text, Selected ? Ui.Medium : Ui.Body,
                    new Rectangle(left, 0, Width - left - Ui.S(8), Height), colors.Text,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
                return;
            }
            TextRenderer.DrawText(g, Text, Font, r, text, TextFormatFlags.HorizontalCenter
                | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        }
    }

    /// Поле ввода с подписью.
    public class Field : Panel, IArrange
    {
        public readonly TextBox Box;
        readonly Label caption;
        readonly Palette colors;

        public Field(Palette colors, string label, string value)
        {
            this.colors = colors;
            BackColor = colors.Field;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw, true);
            caption = new Label
            {
                Text = label, Font = Ui.Small, ForeColor = colors.Muted, AutoSize = true,
                Location = new Point(Ui.S(12), Ui.S(5)), UseMnemonic = false, BackColor = colors.Field,
            };
            caption.Click += (s, e) => Box.Focus();
            Box = new TextBox
            {
                Text = value, Font = Ui.Body, BorderStyle = BorderStyle.None,
                BackColor = colors.Field, ForeColor = colors.Text, AccessibleName = label,
            };
            Box.GotFocus += (s, e) => Invalidate();
            Box.LostFocus += (s, e) => Invalidate();
            Controls.Add(Box);
            Controls.Add(caption);
            Height = Ui.S(52);
            Click += (s, e) => Box.Focus();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent == null ? colors.Back : Parent.BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = new Rectangle(0, 0, Width - 1, Height - 1);
            using (var path = Ui.Round(r, Ui.S(4)))
            using (var brush = new SolidBrush(colors.Field))
            using (var pen = new Pen(colors.Line))
            {
                g.FillPath(brush, path);
                g.DrawPath(pen, path);
            }
            if (Box.Focused)
                using (var pen = new Pen(colors.Accent, Ui.S(2)))
                    g.DrawLine(pen, Ui.S(4), Height - Ui.S(2), Width - Ui.S(4), Height - Ui.S(2));
        }

        public int Arrange(int width)
        {
            var height = Math.Max(Ui.S(52), Ui.S(25) + Box.PreferredHeight + Ui.S(6));
            Size = new Size(width, height);
            Box.SetBounds(Ui.S(13), Ui.S(26), Math.Max(1, width - Ui.S(26)), Box.PreferredHeight);
            return height;
        }
    }

    /// Прокручиваемая колонка по центру окна.
    public class Scroller : Panel
    {
        public readonly Stack Content = new Stack { Padding = new Padding(Ui.S(16)), Gap = Ui.S(10) };
        readonly Palette colors;

        public Scroller(Palette colors)
        {
            this.colors = colors;
            Dock = DockStyle.Fill;
            AutoScroll = true;
            BackColor = colors.Back;
            Controls.Add(Content);
        }

        public void Arrange()
        {
            if (ClientSize.Width <= 0) return;
            var scrolled = -AutoScrollPosition.Y;
            AutoScrollPosition = Point.Empty;
            // Место под вертикальную полосу оставляем всегда: тогда нет горизонтальной.
            var room = Width - SystemInformation.VerticalScrollBarWidth;
            var width = Math.Max(1, Math.Min(room, Ui.S(760)));
            Content.Arrange(width);
            Content.Location = new Point((room - width) / 2, 0);
            AutoScrollPosition = new Point(0, scrolled);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            colors.ScrollBars(this);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            Arrange();
        }

        /// Прокрутка не должна прыгать к элементу в фокусе.
        protected override Point ScrollToControl(Control active)
        {
            return DisplayRectangle.Location;
        }
    }
}
