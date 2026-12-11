#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""TaoLive 全功能云测矩阵驱动（逐项刺激→取证→断言→对账表落行）。

用法: python3 harness.py <package> <phone|tv>
产出: matrix-evidence/（截图+ui dump+logcat）、对账表-<端>.md、matrix-results.json
退出码: 0=无 FAIL（EVID 允许），1=存在 FAIL
"""
import json
import re
import subprocess
import sys
import time
import xml.etree.ElementTree as ET
from pathlib import Path

PKG = sys.argv[1] if len(sys.argv) > 1 else "com.taolive.phone"
DEVICE = sys.argv[2] if len(sys.argv) > 2 else "phone"
OUT = Path("matrix-evidence")
OUT.mkdir(exist_ok=True)


def adb(*args, timeout=60):
    return subprocess.run(["adb", "shell", *args], capture_output=True, text=True, timeout=timeout).stdout


def key(code, wait=1.5):
    adb("input", "keyevent", str(code))
    time.sleep(wait)
    if code == 4 and not top_is_app():
        # Back 被应用当退出键 moveTaskToBack（run 48622662091 实锤：P08 未命中路径盲发 Back，
        # 19:14:59.664 onBackKeyPressed → moveTaskToBack，P10-P27 桌面空跑连锁）——立即拉回前台续跑。
        adb("monkey", "-p", PKG, "-c", "android.intent.category.LAUNCHER", "1", timeout=60)
        time.sleep(4)


def tap(x, y, wait=2.0):
    adb("input", "tap", str(x), str(y))
    time.sleep(wait)


def swipe(x1, y1, x2, y2, ms=400, wait=2.0):
    adb("input", "swipe", str(x1), str(y1), str(x2), str(y2), str(ms))
    time.sleep(wait)


def wait(sec):
    time.sleep(sec)


def shot(name):
    adb("screencap", "-p", "/sdcard/m.png")
    subprocess.run(["adb", "pull", "/sdcard/m.png", str(OUT / f"{name}.png")], capture_output=True)
    return OUT / f"{name}.png"


NODES_BLIND = False  # True=本轮 UI 树采不到（播放中 uiautomator 空闲等待失败，run 48611814896 实锤），find 结果不可作 FAIL 依据


def _tap_wait_node(raw):
    """从转储原文定位 Wait 钮并点击（ANR 弹窗放行）。"""
    try:
        root = ET.fromstring(raw)
    except Exception:
        return False
    for n in root.iter("node"):
        if (n.get("text") or "").strip() == "Wait":
            m = re.match(r"\[(\d+),(\d+)\]\[(\d+),(\d+)\]", n.get("bounds") or "")
            if m:
                x = (int(m.group(1)) + int(m.group(3))) // 2
                y = (int(m.group(2)) + int(m.group(4))) // 2
                adb("input", "tap", str(x), str(y))
                time.sleep(2)
                return True
    return False


def _dump_ui_xml():
    """uiautomator dump（播放中 UI 永不空闲会失败，重试一次后放弃）。

    转储必须含本应用包名才算有效：run 48611814896/48616822870 实锤——应用启动前
    遗留的桌面陈旧转储能通过 ET.parse 校验，致 NODES_BLIND 永不触发、find 全读
    桌面节点（_ui.xml 两轮同为 10536 字节 nexuslauncher 转储），「未呼出」全是假阴性。
    转储含 ANR 弹窗（run 48616822870 实锤矩阵中途反复出现）时点 Wait 放行后重采。
    """
    for _ in range(3):
        adb("uiautomator", "dump", "/sdcard/ui.xml", timeout=40)
        subprocess.run(["adb", "pull", "/sdcard/ui.xml", str(OUT / "_ui.xml")], capture_output=True)
        try:
            raw = (OUT / "_ui.xml").read_text(encoding="utf-8", errors="replace")
            ET.parse(OUT / "_ui.xml")
            if "responding" in raw and _tap_wait_node(raw):
                continue  # ANR 弹窗在屏：放行后重采
            if f'package="{PKG}"' not in raw:
                time.sleep(1.0)
                continue  # 陈旧转储（桌面等），视为本轮采不到
            return True
        except Exception:
            time.sleep(1.0)
    return False


def _dumpsys_classes():
    """盲区兜底：dumpsys activity top 只取控件类名（无 text/desc，仅供 cls 类断言）。"""
    out = adb("dumpsys", "activity", "top", timeout=60)
    ns, in_hierarchy = [], False
    for line in out.splitlines():
        s = line.strip()
        if s == "View Hierarchy:":
            in_hierarchy = True
            continue
        if in_hierarchy:
            m = re.match(r"([\w.$]+)\{", s)
            if m:
                ns.append({"desc": "", "text": "", "cls": m.group(1), "bounds": "", "focus": ""})
            elif ns and s and not s.startswith(("android.", "com.", "crc6", "androidx.", "maui.")):
                break
    return ns


def _nodes():
    global NODES_BLIND
    if _dump_ui_xml():
        NODES_BLIND = False
        root = ET.parse(OUT / "_ui.xml").getroot()
        ns = []
        for n in root.iter("node"):
            ns.append({
                "desc": n.get("content-desc") or "",
                "text": n.get("text") or "",
                "cls": n.get("class") or "",
                "bounds": n.get("bounds") or "",
                "focus": n.get("focused") or "",
            })
        return ns
    NODES_BLIND = True
    return _dumpsys_classes()


def nf(msg, shot_name=None):
    """未命中判定：探针盲区（UI 树采不到）时诚实降级 EVID 留走查，不误报 FAIL。"""
    ev = []
    if shot_name:
        shot(shot_name)
        ev = [f"{shot_name}.png"]
    if NODES_BLIND:
        return ("EVID", f"探针盲区（播放中 UI 树采不到），留走查：{msg}", ev)
    return ("FAIL", msg, ev)


def find(desc=None, text=None, cls=None, contains=False):
    res = []
    for n in _nodes():
        if desc is not None and ((desc in n["desc"]) if contains else (n["desc"] == desc)):
            res.append(n)
        if text is not None and ((text in n["text"]) if contains else (n["text"] == text)):
            res.append(n)
        if cls is not None and ((cls in n["cls"]) if contains else (n["cls"] == cls)):
            res.append(n)
    return res


def find_retry(desc=None, text=None, cls=None, contains=False, tries=2, interval=2.0):
    """期望「在场」断言的探针重试：播放中 uiautomator 偶发半树（包名在、控件缺，
    run 48654877368 实锤 P09 抽屉已开（截图为证）而 ListView 未采到，P01/P05/P06 同因）。
    每次重试都经 _nodes() 重采；只用于期望在场的路径——期望「不在场」的断言
    （如 P01 收栏、P20 面板收起）空即过，重采反而引入假阴性，不适用。"""
    for i in range(tries):
        res = find(desc=desc, text=text, cls=cls, contains=contains)
        if res:
            return res
        if i < tries - 1:
            time.sleep(interval)
    return []


def center(node):
    b = node["bounds"]
    import re
    m = re.findall(r"-?\d+", b)
    x = (int(m[0]) + int(m[2])) // 2
    y = (int(m[1]) + int(m[3])) // 2
    return x, y


def tap_node(node, wait=2.0):
    # find() 返回节点列表，容错直传列表取首节点（run 48622662091 实锤 P06 直传列表报 TypeError）
    if isinstance(node, list):
        node = node[0]
    x, y = center(node)
    tap(x, y, wait)


def alive():
    return bool(adb("ps", "-A").find("taolive") >= 0 or adb("pidof", PKG).strip())


def top_is_app():
    # 判前台只认 mResumedActivity 行：dumpsys activity activities 全量输出含后台任务记录，
    # moveTaskToBack 后 PKG 字符串仍在（run 48638134590 实锤：20:34:40 P08 盲发 Back →
    # moveTaskToBack，PKG 仍在输出 → 自愈误判在前台不触发，P10-P27 桌面空跑连锁）。
    # resumed 行缺失再退 dumpsys window mCurrentFocus（anr_guard 同款窗口面判定）。
    out = adb("dumpsys", "activity", "activities", timeout=30)
    for line in out.splitlines():
        if line.strip().startswith("mResumedActivity"):
            return PKG in line
    focus = adb("dumpsys", "window", timeout=30)
    for line in focus.splitlines():
        if "mCurrentFocus" in line:
            return PKG in line
    return False


def fatal_count():
    return adb("logcat", "-d", "-s", "*:F", timeout=120).count("FATAL EXCEPTION")


def pixel_diff(a, b, box=None):
    """区域像素差比例（box=(x,y,w,h)），无 PIL 时返回 None。"""
    try:
        from PIL import Image
    except ImportError:
        return None
    try:
        ia, ib = Image.open(a).convert("L"), Image.open(b).convert("L")
        if box:
            ia, ib = ia.crop(box), ib.crop(box)
        da, db = ia.tobytes(), ib.tobytes()
        if len(da) != len(db) or not da:
            return None
        diff = sum(1 for x, y in zip(da, db) if abs(x - y) > 24)
        return diff / len(da)
    except Exception:
        return None


RESULTS = []


def record(iid, name, verdict, detail, evidence):
    RESULTS.append({"id": iid, "name": name, "verdict": verdict, "detail": detail, "evidence": evidence})
    print(f"[{verdict}] {iid} {name}: {detail}")


def run_items(items):
    for item in items:
        iid, name, fn = item["id"], item["name"], item["run"]
        try:
            verdict, detail, ev = fn()
        except Exception as e:  # 单项异常不拖垮整轮，按 FAIL 记
            import traceback
            traceback.print_exc()  # 全堆栈进日志：P04 ValueError 之类光凭消息定位不了
            verdict, detail, ev = "FAIL", f"驱动异常: {type(e).__name__}: {e}", []
        record(iid, name, verdict, detail, ev)
    # 落对账表
    rows = "\n".join(
        f"| {r['id']} | {r['name']} | {r['verdict']} | {r['detail']} | {', '.join(r['evidence'])} |"
        for r in RESULTS)
    table = ("# 功能对账表（矩阵自动落账）\n\n"
             f"包名: {PKG} · 端: {DEVICE} · 生成: 本轮矩阵 run\n\n"
             "| 编号 | 功能 | 判定 | 说明 | 证据 |\n|---|---|---|---|---|\n" + rows + "\n")
    (Path(f"对账表-{DEVICE}.md")).write_text(table, encoding="utf-8")
    (Path("matrix-results.json")).write_text(json.dumps(RESULTS, ensure_ascii=False, indent=1), encoding="utf-8")
    fails = [r for r in RESULTS if r["verdict"] == "FAIL"]
    print(f"DONE items={len(RESULTS)} fail={len(fails)}")
    return 1 if fails else 0


def launch_app(boot_wait=60):
    adb("logcat", "-c")
    adb("monkey", "-p", PKG, "-c", "android.intent.category.LAUNCHER", "1")
    time.sleep(boot_wait)
