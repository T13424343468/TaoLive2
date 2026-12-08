#!/usr/bin/env bash
# TaoLive2 壳云真机逐页亲验（公仓 Actions Android 模拟器）。
# 红绿都报：任一必验页启动/截图失败即红灯；截图全量上传 artifact。
# dump 修复：uiautomator dump 的自定义路径参数在部分系统版本被忽略，
# 统一走默认路径 /sdcard/window_dump.xml，pull 后校验文件大小，MISS 时打印实际文本清单。
# 五项补齐（da58be8）适配：三键导航逐级回退（诊断→设置→主页）、回放弹层（续播选择）、
# 节目单官方 EPG（行尾 ☰，等官方接口回包再截）、真实台标（01-home 截图可见）。
set -u
mkdir -p shots
APK=src/TaoLive2.Shell/bin/Debug/net10.0-android36.0/android-x64/com.taolive2.shell-Signed.apk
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
# 全状态采集（老板令 2026-12-08：所有页面+子页面+每页不同状态分类入册）
dump; tap_text "收藏" || true; sleep 1; shot 01b-home-fav-empty
dump; tap_text "全部" || true; sleep 1
dump; tap_text "录制任务"; shot 02-tasks
dump; tap_text "返回"; sleep 1

dump; tap_text "合集"; shot 03-albums
dump; tap_text "U17世界杯" || true; sleep 1
# 回放弹层（可选验）：展开合集 → ▶ 进回放页（续播选择弹层）→ 从头播放
dump; PB=$(python3 scripts/tapfind.py "▶" 2>/dev/null || true)
if [ -n "$PB" ]; then
  adb shell input tap $PB; sleep 2; shot 04b-recplay-resume
  dump; RB=$(python3 scripts/tapfind.py "从头播放" 2>/dev/null || true)
  if [ -n "$RB" ]; then adb shell input tap $RB; sleep 2; shot 04c-recplay; fi
  # 回放页弹层状态：倍速(1.0x 钮) / 循环 / 比例 / 信息；选项用弹层内精确唯一文案，避免双向包含点到暗幕
  dump; tap_text "1.0x" || true; sleep 1; shot 04d-speed-sheet
  dump; tap_text "0.5x" || true; sleep 1
  dump; tap_text "循环" || true; sleep 1; shot 04e-loop-sheet
  dump; tap_text "列表循环" || true; sleep 1
  dump; tap_text "比例" || true; sleep 1; shot 04f-ratio-sheet
  dump; tap_text "裁剪" || true; sleep 1
  dump; tap_text "信息" || true; sleep 1; shot 04g-info-sheet
  adb shell input keyevent 4; sleep 1
  # 弹层若还在先退键收层，再退键回合集页
  dump; if python3 scripts/tapfind.py "从头播放" >/dev/null 2>&1; then adb shell input keyevent 4; sleep 1; fi
  adb shell input keyevent 4; sleep 1
fi
shot 04-albums-expanded
dump; tap_text "返回"; sleep 1
dump; tap_text "设置"; shot 05-settings
adb shell input swipe 160 500 160 150 300; sleep 1
shot 05a-settings-scrolled
# 老板令（2026-12-08）：设置子页面逐页亲验——运行统计/诊断日志/进阶调优/关于·开源许可
dump; tap_text "运行统计" || true; shot 05b-stats
dump; tap_text "返回"; sleep 1
dump; tap_text "诊断日志" || true; shot 06-diag
dump; tap_text "崩溃日志" || true; sleep 1; shot 06b-diag-crash
dump; tap_text "自诊断" || true; sleep 1; shot 06c-diag-self
dump; tap_text "返回"; sleep 1
dump; tap_text "进阶调优" || true; shot 05c-tune
dump; tap_text "返回"; sleep 1
dump; tap_text "关于·开源许可" || true; shot 05d-about
dump; tap_text "返回"; sleep 1
adb shell input swipe 160 150 160 500 300; sleep 1
# 三键逐级回退：设置 → 主页
dump; tap_text "返回"; sleep 1
# 节目单（官方 EPG）：行尾 ☰ 进节目单，等官方接口回包再截
dump; tap_text "☰" || true; sleep 6; shot 07-guide
dump; tap_text "预约录制" || true; sleep 1; shot 07b-guide-booked
dump; tap_text "已预约" || true; sleep 1
# EPG 取数留证：应用内 CntvEpg 日志（成败均记），连同全量 logcat 落 artifact
adb logcat -d -s CntvEpg:* > shots/epg-log.txt 2>&1 || true
adb logcat -d > shots/logcat-full.txt 2>&1 || true
dump; tap_text "返回"; sleep 1
dump; tap_text "CCTV-1 综合" || true; shot 08-player
adb shell input keyevent 4; sleep 1  # 播放页=全屏手势页无「返回」钮，系统返回键退出（2.0接线后播放页为Phone界面层）

echo "===== 云真机逐页结果 ====="
ls -la shots/
if [ "$FAIL" = "0" ]; then echo "GREEN: 全部页面截图成功"; else echo "RED: 存在失败页，见日志"; fi
exit $FAIL
