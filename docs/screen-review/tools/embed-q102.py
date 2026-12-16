#!/usr/bin/env python3
"""rev1/Q1-02.html을 고친 뒤, 대본 시안들 안에 넣어 둔 사본을 다시 맞춘다.

    python3 docs/screen-review/tools/embed-q102.py

대본 시안(Q1-01의 수정본들)은 파일 하나로 열려야 해서 연출 화면(Q1-02 수정본)을
<script type="text/plain" id="q102"> 안에 통째로 담고 있다.
"""
import io, os
here = os.path.dirname(os.path.abspath(__file__))
root = os.path.join(here, '..')
src = io.open(os.path.join(root, 'rev1', 'Q1-02.html'), encoding='utf-8').read()
assert '<!--' not in src, 'HTML 주석이 있으면 담을 수 없다'
head = '<script type="text/plain" id="q102">'
for name in ('rev1/Q1-01.html', 'rev2/Q1-01.html'):
    path = os.path.join(root, name)
    dst = io.open(path, encoding='utf-8').read()
    a = dst.index(head) + len(head)
    b = dst.index('</script>', a)
    new = dst[:a] + src.replace('</script', '<\\/script') + dst[b:]
    if new != dst:
        io.open(path, 'w', encoding='utf-8').write(new)
        print(name, '안의 사본을 바꿨다.')
    else:
        print(name, '이미 같다.')
