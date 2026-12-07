"""在 uiautomator dump 的 ui.xml 里按 text 找控件中心坐标（云真机导航用）。"""
import sys, re
import xml.etree.ElementTree as ET

want = sys.argv[1]
t = ET.parse('ui.xml').getroot()
for n in t.iter('node'):
    if n.get('text') == want:
        x1, y1, x2, y2 = map(int, re.findall(r'\d+', n.get('bounds')))
        print((x1 + x2) // 2, (y1 + y2) // 2)
        sys.exit(0)
sys.exit(1)
