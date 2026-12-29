import zipfile, os, re, sys, html

HELPDIR = r"D:\Program Files\Siemens\Automation\Portal V20\Help\zh-CN"
TERMS = ["COPY_BLK", "FILL_BLK", "BCD_TO_INT", "DWORD_BCD_TO_DINT", "LOWER_BOUND", "UPPER_BOUND", "CountOfElements", "COUNT_OF_ELEMENTS"]
ZIPS = [
    "ProgSCL2MzhCN.zip", "ProgSCL34zhCN.zip", "ProgBlockSCLzhCN.zip",
    "ProgExtInstr2MzhCN.zip", "ProgExtInstr34zhCN.zip",
    "ProgBasInstr2MzhCN.zip", "ProgInstructionsMain2MzhCN.zip",
    "ProgPLCMain2MzhCN.zip", "InstructionsIdentzhCN.zip", "CTInstructionsIdentzhCN.zip",
    "ProgRef2MzhCN.zip", "ErrorSCLEditorzhCN.zip", "ErrorSCLPllzhCN.zip",
]

def strip_html(s):
    s = re.sub(r"(?is)<(script|style)[^>]*>.*?</\1>", " ", s)
    s = re.sub(r"(?is)<br\s*/?>|</p>|</div>|</tr>|</li>|</h\d>", "\n", s)
    s = re.sub(r"(?s)<[^>]+>", " ", s)
    s = html.unescape(s)
    s = re.sub(r"[ \t\r\f\v]+", " ", s)
    s = re.sub(r"\n\s*\n+", "\n", s)
    return s.strip()

def scan(zip_name):
    path = os.path.join(HELPDIR, zip_name)
    if not os.path.exists(path):
        print("MISSING", zip_name); return
    hits = {}
    with zipfile.ZipFile(path) as z:
        for info in z.infolist():
            if info.is_dir() or info.file_size > 8_000_000: continue
            if not info.filename.lower().endswith((".htm", ".html", ".xhtml", ".txt", ".xml")): continue
            try:
                raw = z.read(info)
            except Exception:
                continue
            txt = raw.decode("utf-8", "ignore")
            up = txt.upper()
            for term in TERMS:
                if term.upper() in up:
                    hits.setdefault(term, []).append(info.filename)
                    break
    if hits:
        print("\nZIP", zip_name)
        for term, files in hits.items():
            print(" ", term, len(files))
            for f in files[:10]: print("    ", f)

def extract(zip_name, name):
    path = os.path.join(HELPDIR, zip_name)
    with zipfile.ZipFile(path) as z:
        raw = z.read(name)
    for enc in ("utf-8", "gb18030", "utf-16"):
        try:
            txt = raw.decode(enc)
            break
        except Exception:
            txt = raw.decode("utf-8", "ignore")
    txt = strip_html(txt)
    print("\n=====", zip_name, "::", name, "=====")
    low = txt.lower()
    positions = []
    for term in TERMS:
        start = 0
        while True:
            i = low.find(term.lower(), start)
            if i < 0: break
            positions.append(i); start = i + len(term)
    if not positions:
        print(txt[:6000]); return
    shown = []
    for i in positions[:12]:
        a = max(0, i - 1200); b = min(len(txt), i + 3500)
        if shown and a <= shown[-1][1]: shown[-1] = (shown[-1][0], max(shown[-1][1], b))
        else: shown.append((a, b))
    for a, b in shown[:6]:
        print(txt[a:b]); print("\n---\n")

if __name__ == "__main__":
    if len(sys.argv) == 1:
        for zn in ZIPS: scan(zn)
    elif sys.argv[1] == "extract":
        extract(sys.argv[2], sys.argv[3])
