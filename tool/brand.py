# Название, значок и разрешения для папок, созданных `flutter create`.
import pathlib
import shutil

NAME = 'Кто кому должен'
BRAND = pathlib.Path('assets/brand')


def replace(path, old, new):
    text = path.read_text(encoding='utf-8')
    if old not in text:
        raise SystemExit(f'{path}: не найдено {old!r}')
    path.write_text(text.replace(old, new, 1), encoding='utf-8')


def android():
    main = pathlib.Path('android/app/src/main')
    manifest = main / 'AndroidManifest.xml'
    replace(manifest, '<application',
            '<uses-permission android:name="android.permission.INTERNET"/>\n    <application')
    replace(manifest, 'android:label="splitbill"', f'android:label="{NAME}"')
    res = main / 'res'
    for density in ['mdpi', 'hdpi', 'xhdpi', 'xxhdpi', 'xxxhdpi']:
        folder = res / f'mipmap-{density}'
        shutil.copy(BRAND / f'legacy-{density}.png', folder / 'ic_launcher.png')
        shutil.copy(BRAND / f'fg-{density}.png', folder / 'ic_launcher_foreground.png')
    (res / 'mipmap-anydpi-v26').mkdir(exist_ok=True)
    (res / 'mipmap-anydpi-v26/ic_launcher.xml').write_text(
        '<?xml version="1.0" encoding="utf-8"?>\n'
        '<adaptive-icon xmlns:android="http://schemas.android.com/apk/res/android">\n'
        '    <background android:drawable="@color/ic_launcher_background"/>\n'
        '    <foreground android:drawable="@mipmap/ic_launcher_foreground"/>\n'
        '</adaptive-icon>\n', encoding='utf-8')
    (res / 'values/ic_launcher_background.xml').write_text(
        '<?xml version="1.0" encoding="utf-8"?>\n<resources>\n'
        '    <color name="ic_launcher_background">#006A60</color>\n</resources>\n',
        encoding='utf-8')


def windows():
    runner = pathlib.Path('windows/runner')
    shutil.copy(BRAND / 'app_icon.ico', runner / 'resources/app_icon.ico')
    # Только ASCII: компилятор Windows может неверно прочитать кириллицу.
    title = ''.join(c if ord(c) < 128 else f'\\u{ord(c):04x}' for c in NAME)
    replace(runner / 'main.cpp', 'L"splitbill"', f'L"{title}"')


if pathlib.Path('android').exists():
    android()
if pathlib.Path('windows').exists():
    windows()
