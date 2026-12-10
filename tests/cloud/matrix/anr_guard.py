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
    subprocess.run(["adb", "shell", "uiautomator", "dump", "/sdcard/ui.xml"], capture_output=True, timeout=60)
    subprocess.run(["adb", "pull", "/sdcard/ui.xml", "ui-anr.xml"], capture_output=True)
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


if __name__ == "__main__":
    main()
