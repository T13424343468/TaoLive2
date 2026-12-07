#!/usr/bin/env bash
# TaoLive2 壳八页云真机逐页亲验（公仓 Actions Android 模拟器）。
# 红绿都报：任一页启动/截图失败即红灯；截图全量上传 artifact。
# dump 修复：uiautomator dump 的自定义路径参数在部分系统版本被忽略，
# 统一走默认路径 /sdcard/window_dump.xml，pull 后校验文件大小，MISS 时打印实际文本清单。
set -u
mkdir -p shots
APK=src/TaoLive2.Shell/bin/Debug/net10.0-android36.0/com.taolive2.shell-Signed.apk
FAIL=0

adb install -r "$APK" || { echo "RED: install failed"; exit 1; }
adb shell monkey -p com.taolive2.shell -c android.intent.category.LAUNCHER 1 >/dev/null
sleep 8
adb logcat -d > shots/logcat-launch.txt 2>&1 || true

shot(){ adb shell screencap -p /sdcard/_s.png && adb pull /sdcard/_s.png "shots/$1.png" >/dev/null && echo "== $1 captured" || { echo "RED: shot $1"; FAIL=1; }; }
dump(){
  adb shell uiautomator dump >/dev/null 2>&1
  if adb pull /sdcard/window_dump.xml ui.xml >/dev/null 2>&1 && [ -s ui.xml ]; then
    echo "DUMP: ui.xml $(wc -c < ui.xml) bytes"
  else
    echo "DUMP: window_dump.xml 拉取失败或为空"
    adb shell ls -la /sdcard/ 2>/dev/null | head -20 || true
  fi
}
tap_text(){
  local b; b=$(python3 scripts/tapfind.py "$1" 2>/dev/null) || true
  if [ -n "$b" ]; then adb shell input tap $b; sleep 2; echo "TAP: $1"; else
    echo "MISS: $1 —— 当前界面可见文本："
    python3 scripts/tapfind.py --list 2>/dev/null | head -20 || true
    FAIL=1
  fi
}

shot 01-home
dump; tap_text "录制任务"; shot 02-tasks
dump; tap_text "返回"; sleep 1
dump; tap_text "合集"; shot 03-albums
dump; tap_text "U17世界杯" || true; shot 04-albums-expanded
dump; tap_text "返回"; sleep 1
dump; tap_text "设置"; shot 05-settings
adb shell input swipe 540 1900 540 500 300; sleep 1
dump; tap_text "诊断日志" || true; shot 06-diag
adb shell input swipe 540 600 540 1900 300; sleep 1
dump; tap_text "返回"; sleep 1
dump; tap_text "☰" || true; shot 07-guide
dump; tap_text "返回"; sleep 1
dump; tap_text "CCTV-1 综合" || true; shot 08-player
dump; tap_text "返回"; sleep 1

echo "===== 云真机逐页结果 ====="
ls -la shots/
if [ "$FAIL" = "0" ]; then echo "GREEN: 八页全部截图成功"; else echo "RED: 存在失败页，见日志"; fi
exit $FAIL
