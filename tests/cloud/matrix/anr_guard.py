#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""ANR 守护：若「isn't responding」系统弹窗在屏，点 Wait 放行。

云机（ARM 转译）冷启动偶发 5 秒输入超时系统弹窗；run 48607195053 实锤：
弹窗自 P02 起压屏，P01-P27 全部交互断言被弹窗吃掉（控制栏/抽屉/设置全未呼出），
P18 时进程被杀。矩阵实弹前跑本守护，弹窗点 Wait 放行，不让系统弹窗污染矩阵。
"""
import re
import subprocess
import sys
import time
import xml.etree.ElementTree as ET


def _dump():
    subprocess.run(["adb", "shell", "uiautomator", "dump", "/sdcard/anr_guard.xml"], capture_output=True, timeout=60)
    subprocess.run(["adb", "pull", "/sdcard/anr_guard.xml", "ui-anr.xml"], capture_output=True)
    try:
        return ET.parse("ui-anr.xml").getroot()
    except Exception:
        return None


def _anr_on_screen(root):
    return any("responding" in (n.get("text") or "") for n in root.iter("node"))


def _tap_wait(root):
    for n in root.iter("node"):
        if (n.get("text") or "").strip() == "Wait":
            m = re.match(r"\[(\d+),(\d+)\]\[(\d+),(\d+)\]", n.get("bounds") or "")
            if m:
                x = (int(m.group(1)) + int(m.group(3))) // 2
                y = (int(m.group(2)) + int(m.group(4))) // 2
                subprocess.run(["adb", "shell", "input", "tap", str(x), str(y)], capture_output=True)
                return True
    return False


def main():
    for _ in range(5):
        root = _dump()
        if root is None:
            return
        if _anr_on_screen(root):
            print("ANR dialog on screen -> tap Wait")
            _tap_wait(root)
            time.sleep(3)
        else:
            return


def _anr_dialog_up():
    """dumpsys 探测 ANR 弹窗窗口：BaseErrorDialog 标题为「Application Error: <pkg>」，
    出现在 dumpsys window 的窗口列表里。探测不占 uiautomator 单例——播放中
    uiautomator dump 与矩阵互斥争抢（失败一次约 10 秒，轮询会把矩阵取证大面积挤成假 EVID），
    只有确认弹窗在屏后才动 uiautomator（此时 App 冻结，dump 秒采，不构成争抢）。"""
    try:
        r = subprocess.run(["adb", "shell", "dumpsys", "window"], capture_output=True, timeout=30)
        return b"Application Error" in r.stdout
    except Exception:
        return False


def _is_phone_1080p():
    r = subprocess.run(["adb", "shell", "wm", "size"], capture_output=True, timeout=30)
    return b"1080x2400" in r.stdout


def loop():
    """矩阵期间后台持续守护：run 48616822870 实锤 ANR 不止冷启动——播放中主线程被
    ARM 转译拖慢照样弹（P01 水位 10 秒仍 ANR），P18 Dpad 确认键还把弹窗默认焦点
    Close app 按下去杀进程。探测走 dumpsys（不占 uiautomator，不与矩阵 dump 争抢）；
    命中后 App 冻结、uiautomator dump 秒采，精确点 Wait；dump 失败且为手机
    1080x2400 时退固定坐标（两轮实测 Wait 键 [70,1299][1010,1425] 中心 540,1362）。
    dump 能采但无 Wait 节点（如崩溃弹窗只有 Close app）不盲点，避免误杀进程。"""
    print("ANR guard loop start (dumpsys probe)", flush=True)
    fixed_fallback = _is_phone_1080p()
    while True:
        try:
            if not _anr_dialog_up():
                time.sleep(5)
                continue
            print("ANR dialog on screen -> tap Wait", flush=True)
            root = _dump()
            if root is not None:
                if _tap_wait(root):
                    time.sleep(3)
                    continue
                print("dialog window up but no Wait node (crash dialog?) -> skip tap", flush=True)
                time.sleep(5)
                continue
            if fixed_fallback:
                print("dump failed under ANR -> fixed-coord tap Wait", flush=True)
                subprocess.run(["adb", "shell", "input", "tap", "540", "1362"],
                               capture_output=True, timeout=30)
            time.sleep(3)
        except Exception as e:
            print(f"guard error: {e}", flush=True)
            time.sleep(5)


if __name__ == "__main__":
    if "--loop" in sys.argv:
        loop()
    else:
        main()
