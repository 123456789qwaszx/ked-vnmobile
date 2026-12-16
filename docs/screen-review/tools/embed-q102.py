#!/usr/bin/env python3
"""rev1/Q1-02.html을 고친 뒤, rev1/Q1-01.html 안에 넣어 둔 사본을 다시 맞춘다.

    python3 docs/screen-review/tools/embed-q102.py

Q1-01 수정본은 파일 하나로 열려야 해서 연출 화면(Q1-02 수정본)을
<script type="text/plain" id="q102"> 안에 통째로 담고 있다.
"""
import io, os
here = os.path.dirname(os.path.abspath(__file__))
rev = os.path.join(here, '..', 'rev1')
src = io.open(os.path.join(rev, 'Q1-02.html'), encoding='utf-8').read()
assert '<!--' not in src, 'HTML 주석이 있으면 담을 수 없다'
dst_path = os.path.join(rev, 'Q1-01.html')
dst = io.open(dst_path, encoding='utf-8').read()
head = '<script type="text/plain" id="q102">'
a = dst.index(head) + len(head)
b = dst.index('</script>', a)
new = dst[:a] + src.replace('</script', '<\\/script') + dst[b:]
if new != dst:
    io.open(dst_path, 'w', encoding='utf-8').write(new)
    print('Q1-01.html 안의 사본을 바꿨다.')
else:
    print('이미 같다.')
