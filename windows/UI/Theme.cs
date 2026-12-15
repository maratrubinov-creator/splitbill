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
        public Color Back, Card, Field, Text, Muted, Accent, OnAccent, Selected, Line, Error;

        public static Palette For(ThemeMode mode)
        {
            var dark = mode == ThemeMode.dark || (mode == ThemeMode.system && SystemDark());
            return dark
                ? new Palette
                {
                    Dark = true,
                    Back = C(0x1A2120), Card = C(0x28302F), Field = C(0x343D3C), Text = C(0xDEE4E2),
                    Muted = C(0xBEC9C6), Accent = C(0x82D5C8), OnAccent = C(0x003731),
                    Selected = C(0x334B47), Line = C(0x6F7977), Error = C(0xFFB4AB),
                }
                : new Palette
                {
                    Back = C(0xE9EFED), Card = C(0xF6FBF9), Field = C(0xDEE4E2), Text = C(0x171D1C),
                    Muted = C(0x3F4947), Accent = C(0x006A60), OnAccent = C(0xFFFFFF),
                    Selected = C(0xCCE8E3), Line = C(0x9AA5A2), Error = C(0xBA1A1A),
                };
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
