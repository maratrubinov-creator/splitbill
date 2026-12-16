// Цвета светлой и тёмной темы.
using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace SplitBill
{
    public class Palette
    {
        public bool Dark;
        /// Back — фон окна, Card — карточки, Field — поля ввода, Selected — выбранный и наведённый элемент,
        /// Line — рамки кнопок, Tint — подложка сумм (оттенок цвета акцента).
        public Color Back, Card, Field, Text, Muted, Accent, OnAccent, Selected, Line, Error, Tint;

        public static Palette For(ThemeMode mode)
        {
            var dark = mode == ThemeMode.dark || (mode == ThemeMode.system && SystemDark());
            var accent = SystemAccent(dark);
            var p = dark
                ? new Palette
                {
                    Dark = true,
                    Back = C(0x202020), Card = C(0x2B2B2B), Field = C(0x323232), Text = C(0xFFFFFF),
                    Muted = C(0xCFCFCF), Accent = accent, OnAccent = C(0x000000),
                    Selected = C(0x3A3A3A), Line = C(0x4D4D4D), Error = C(0xFF99A4),
                }
                : new Palette
                {
                    Back = C(0xF3F3F3), Card = C(0xFFFFFF), Field = C(0xFBFBFB), Text = C(0x1A1A1A),
                    Muted = C(0x5F5F5F), Accent = accent, OnAccent = C(0xFFFFFF),
                    Selected = C(0xE9E9E9), Line = C(0xD1D1D1), Error = C(0xC42B1C),
                };
            p.Tint = Mix(p.Card, p.Accent, dark ? 0.28f : 0.14f);
            return p;
        }

        /// Смесь двух цветов: доля [amount] от [to].
        public static Color Mix(Color from, Color to, float amount)
        {
            return Color.FromArgb(255,
                (int)(from.R + (to.R - from.R) * amount),
                (int)(from.G + (to.G - from.G) * amount),
                (int)(from.B + (to.B - from.B) * amount));
        }

        /// Цвет акцента из настроек Windows. В тёмной теме делаем его светлее, как это делает сама система.
        static Color SystemAccent(bool dark)
        {
            var color = C(0x0067C0);
            try
            {
                var value = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\DWM", "AccentColor", null);
                if (value is int)
                {
                    var abgr = (int)value;
                    color = Color.FromArgb(255, abgr & 255, (abgr >> 8) & 255, (abgr >> 16) & 255);
                }
            }
            catch (Exception) { }
            return dark ? Mix(color, Color.White, 0.35f) : Mix(color, Color.Black, 0.1f);
        }

        static Color C(int rgb)
        {
            return Color.FromArgb(255, (rgb >> 16) & 255, (rgb >> 8) & 255, rgb & 255);
        }

        static bool SystemDark()
        {
            try
            {
                var value = Registry.GetValue(
                    @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                    "AppsUseLightTheme", 1);
                return value is int && (int)value == 0;
            }
            catch (Exception) { return false; }
        }

        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
        static extern int SetWindowTheme(IntPtr window, string app, string ids);

        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Form, object> applied =
            new System.Runtime.CompilerServices.ConditionalWeakTable<Form, object>();

        public void TitleBar(Form form)
        {
            // Заголовок перерисовывается, только если тема действительно сменилась: иначе рамка моргает.
            object last;
            if (applied.TryGetValue(form, out last) && (bool)last == Dark) return;
            applied.Remove(form);
            applied.Add(form, Dark);
            try
            {
                var value = Dark ? 1 : 0;
                DwmSetWindowAttribute(form.Handle, 20, ref value, 4);
                // Windows 11: заголовок и рамка в цвет окна, как у слюдяного фона (Mica) в системных приложениях.
                var caption = Back.R | (Back.G << 8) | (Back.B << 16);
                var border = Mix(Back, Dark ? Color.White : Color.Black, 0.08f);
                var borderValue = border.R | (border.G << 8) | (border.B << 16);
                var text = Text.R | (Text.G << 8) | (Text.B << 16);
                var round = 2;
                DwmSetWindowAttribute(form.Handle, 35, ref caption, 4);
                DwmSetWindowAttribute(form.Handle, 34, ref borderValue, 4);
                DwmSetWindowAttribute(form.Handle, 36, ref text, 4);
                DwmSetWindowAttribute(form.Handle, 33, ref round, 4);
            }
            catch (Exception) { } // старые версии Windows
        }

        public void ScrollBars(Control control)
        {
            try { SetWindowTheme(control.Handle, Dark ? "DarkMode_Explorer" : "Explorer", null); }
            catch (Exception) { }
        }
    }
}
