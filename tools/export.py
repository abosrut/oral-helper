"""Rebuild the Windows study resources and test cases from the macOS sources."""
from pathlib import Path
import re, struct, json
root=Path(__file__).resolve().parents[1]
s=(root/'macos/src/Course.swift').read_text(encoding='utf8')
cards=re.findall(r'Note\("([^"]+)","([^"]+)",\s*"([^"]+)"\)',s)
short=re.findall(r'"([^"]+)":"([^"]+)"',s.split('static let short:')[1].split('static func corrected')[0])
rules=[]
for c,t in re.findall(r'if (has\([^\n]+?) \{\s*return ready\("([^"]+)"\)',s):
 if '&& !has' in c or 'has(' in c:
  rules.append([re.findall(r'(!?)has\("([^"]+)"\)',c),t])
assert len(cards)==31 and len(short)>=12 and len(rules)>=9, (len(cards),len(short),len(rules))
def write(path,o):
 (root/path).write_text(json.dumps(o,ensure_ascii=False,indent=1)+'\n',encoding='utf8')
write('windows/course.json',dict(cards=cards,short=short,rules=rules))
tests=(root/'tests/CheckNotes.swift').read_text(encoding='utf8')
write('tests/cases.json',re.findall(r'\("([^"]+)","([^"]+)"\)',tests))
