#!/bin/bash
# Проверки на эмуляторе: действия в интерфейсе и обновление поверх сборки 8.
set -euo pipefail
pkg=io.github.maratrubinovcreator.splitbill
out=android/app/build/outputs/apk
mkdir -p shots

adb install -r "$out/debug/app-debug.apk"
adb install -r "$out/androidTest/debug/app-debug-androidTest.apk"
adb shell am instrument -w "$pkg.test/androidx.test.runner.AndroidJUnitRunner" | tee instrument.log
grep -q '^OK (' instrument.log
adb pull "/sdcard/Android/data/$pkg/files/shots/." shots/
adb uninstall "$pkg.test"
adb uninstall "$pkg"

# Обновление: ставим прежнюю Flutter-версию, кладём её данные и ставим новую поверх.
curl -fsSL -o old.apk https://github.com/maratrubinov-creator/splitbill-releases/releases/download/build-8/splitbill.apk
adb install old.apk
adb root
adb wait-for-device
adb shell am start -W -n "$pkg/.MainActivity"
sleep 5
adb shell am force-stop "$pkg"
history='[{&quot;id&quot;:&quot;1&quot;,&quot;created&quot;:&quot;2026-12-14T10:00:00.000&quot;,&quot;title&quot;:&quot;Перенос из сборки 8&quot;,&quot;nextId&quot;:2,&quot;people&quot;:{&quot;0&quot;:&quot;Аня&quot;,&quot;1&quot;:&quot;Борис&quot;},&quot;venues&quot;:[{&quot;name&quot;:&quot;Бар&quot;,&quot;payer&quot;:0,&quot;mode&quot;:&quot;equal&quot;,&quot;amount&quot;:100000,&quot;present&quot;:[0,1],&quot;items&quot;:[]}]}]'
cat > flutter.xml <<XML
<?xml version='1.0' encoding='utf-8' standalone='yes' ?>
<map>
    <string name="flutter.history">$history</string>
    <string name="flutter.current">1</string>
</map>
XML
data="/data/data/$pkg"
adb shell mkdir -p "$data/shared_prefs"
adb push flutter.xml "$data/shared_prefs/FlutterSharedPreferences.xml"
owner=$(adb shell stat -c %u "$data" | tr -d '\r')
adb shell chown -R "$owner:$owner" "$data/shared_prefs"
adb shell restorecon -R "$data"
adb install -r splitbill.apk
adb logcat -c
adb shell am start -W -n "$pkg/.MainActivity"
sleep 8
adb exec-out screencap -p > shots/7-upgrade.png
adb shell cat "$data/shared_prefs/splitbill.xml" | tee migrated.xml
grep -q 'Перенос из сборки 8' migrated.xml
adb shell pidof "$pkg"
