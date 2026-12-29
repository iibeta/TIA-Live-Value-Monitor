import zipfile, os, re, sys, html
HELPDIR = r"D:\Program Files\Siemens\Automation\Portal V20\Help\zh-CN"
TERMS = ["COPY_BLK", "FILL_BLK", "BCD_TO_INT", "DWORD_BCD_TO_DINT", "MAX_BCD_TO_DINT", "BCD16_TO_INT", "BCD32_TO_DINT", "INT_TO_BCD16", "DINT_TO_BCD32", "LOWER_BOUND", "UPPER_BOUND", "CountOfElements"]
def strip_html(s):
    s = re.sub(r"(?is)<(script|style)[^>]*>.*?</\1>", " ", s)
    s = re.sub(r"(?is)<br\s*/?>|</p>|</div>|</tr>|</li>|</h\d>|</td>", "\n", s)
    s = re.sub(r"(?s)<[^>]+>", " ", s)
    s = html.unescape(s)
    s = re.sub(r"[ \t\r\f\v]+", " ", s)
    s = re.sub(r"\n\s*\n+", "\n", s)
    return s.strip()
for zn in sorted(os.listdir(HELPDIR)):
    if not zn.lower().endswith('.zip'): continue
    low = zn.lower()
    if not any(k in low for k in ('prog', 'instr', 'scl', 'ident', 'ctplc', 'ext')): continue
    path = os.path.join(HELPDIR, zn)
    try:
        with zipfile.ZipFile(path) as z:
            hits = {}
            for info in z.infolist():
                if info.is_dir() or info.file_size > 4_000_000: continue
                if not info.filename.lower().endswith(('.htm','.html','.xhtml','.xml','.txt')): continue
                try: raw = z.read(info)
                except Exception: continue
                txt = raw.decode('utf-8','ignore')
                up = txt.upper()
                for term in TERMS:
                    if term.upper() in up:
                        hits.setdefault(term, []).append(info.filename)
            if hits:
                print('ZIP', zn)
                for term, files in hits.items():
                    print(' ', term, len(files), files[:8])
    except Exception as e:
        print('ERR', zn, e)
