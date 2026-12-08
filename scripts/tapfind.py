"""在 uiautomator dump 的 ui.xml 里按 text/content-desc 找控件中心坐标（云真机导航用）。

用法：
  tapfind.py <text>        输出匹配节点的中心坐标；找不到时退出码 1
  tapfind.py --list        打印当前界面全部可见文本（诊断用）
"""
import sys, re
import xml.etree.ElementTree as ET

UI = 'ui.xml'


def load():
    try:
        return ET.parse(UI).getroot()
    except Exception:
        return None


def node_text(n):
    return n.get('text') or n.get('content-desc') or ''


def center(n):
    x1, y1, x2, y2 = map(int, re.findall(r'\d+', n.get('bounds')))
    return (x1 + x2) // 2, (y1 + y2) // 2


def main():
    root = load()
    if root is None:
        print('ui.xml 不存在或解析失败', file=sys.stderr)
        sys.exit(2)

    if len(sys.argv) > 1 and sys.argv[1] == '--list':
        seen = [node_text(n) for n in root.iter('node')]
        seen = [t for t in seen if t.strip()]
        print('\n'.join(seen) if seen else '(无文本节点)')
        sys.exit(0)

    want = sys.argv[1]
    # 只认屏幕内节点：ListView 回收的屏外节点也会进 dump，点到它们等于点空
    root_b = root.get('bounds') or root.find('node').get('bounds') if root.find('node') is not None else None
    def on_screen(n):
        m = re.findall(r'-?\d+', n.get('bounds', ''))
        if len(m) != 4:
            return False
        x1, y1, x2, y2 = map(int, m)
        if x2 <= x1 or y2 <= y1:
            return False
        sw = root.get('bounds')
        if sw:
            nums = list(map(int, re.findall(r'-?\d+', sw)))
            if len(nums) == 4:
                return x1 < nums[2] and x2 > nums[0] and y1 < nums[3] and y2 > nums[1]
        return True
    nodes = [n for n in root.iter('node') if on_screen(n)]
    # 先精确匹配；再退回包含匹配（双向），兼容「‹ 返回」等带前缀文本
    for exact in (True, False):
        for n in nodes:
            t = node_text(n)
            if not t:
                continue
            hit = (t == want) if exact else (want in t or t in want)
            if hit:
                x, y = center(n)
                print(x, y)
                sys.exit(0)
    sys.exit(1)


if __name__ == '__main__':
    main()
