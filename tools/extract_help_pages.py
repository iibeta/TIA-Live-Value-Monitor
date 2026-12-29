import zipfile, os, re, html
HELPDIR = r"D:\Program Files\Siemens\Automation\Portal V20\Help\zh-CN"
OUT = os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), "preview", "help_extract")
os.makedirs(OUT, exist_ok=True)
PAGES = [
 ("BCD_TO_INT", "ProgDatentypenzhCN.zip", "65883487371/21488844939.htm"),
 ("DWORD_BCD_TO_DINT", "ProgDatentypenzhCN.zip", "65883487371/21488845707.htm"),
 ("BCD16_TO_INT", "ProgDatentypenzhCN.zip", "65883487371/21033853195.htm"),
 ("BCD32_TO_DINT", "ProgDatentypenzhCN.zip", "65883487371/21033853963.htm"),
 ("INT_TO_BCD16", "ProgDatentypenzhCN.zip", "65883487371/20926017675.htm"),
 ("DINT_TO_BCD32", "ProgDatentypenzhCN.zip", "65883487371/20926018443.htm"),
 ("COUNT_OF_ELEMENTS", "ProgDatentypenzhCN.zip", "65883487371/60107746443.htm"),
 ("FILL_BLK_datatype", "ProgDatentypenzhCN.zip", "65883487371/94603230859.htm"),
 ("LOWER_BOUND_datatype", "ProgDatentypenzhCN.zip", "65883487371/10866766731.htm"),
 ("UPPER_BOUND_datatype", "ProgDatentypenzhCN.zip", "65883487371/96307421195.htm"),
 ("FILL_BLK_1", "ProgSCL2MzhCN.zip", "15889037451/18633127691.htm"),
 ("FILL_BLK_2", "ProgSCL2MzhCN.zip", "15889037451/18633172235.htm"),
 ("FILL_BLK_3", "ProgSCL2MzhCN.zip", "15889037451/18633173003.htm"),
 ("FILL_BLK_4", "ProgSCL2MzhCN.zip", "15889037451/38934132747.htm"),
 ("COUNT_1", "ProgSCL2MzhCN.zip", "15889037451/146790967563.htm"),
 ("COUNT_2", "ProgSCL2MzhCN.zip", "15889037451/58846445835.htm"),
 ("COUNT_3", "ProgSCL2MzhCN.zip", "15889037451/58929839371.htm"),
 ("COUNT_4", "ProgSCL2MzhCN.zip", "15889037451/58929850123.htm"),
 ("LOWER_BOUND_1", "ProgSCL2MzhCN.zip", "15889037451/81882387467.htm"),
 ("LOWER_BOUND_2", "ProgSCL2MzhCN.zip", "15889037451/81882533131.htm"),
 ("UPPER_BOUND_1", "ProgSCL2MzhCN.zip", "15889037451/81882535691.htm"),
]
def strip_html(s):
    s = re.sub(r"(?is)<(script|style)[^>]*>.*?</\1>", " ", s)
    s = re.sub(r"(?is)<br\s*/?>|</p>|</div>|</tr>|</li>|</h\d>|</td>", "\n", s)
    s = re.sub(r"(?s)<[^>]+>", " ", s)
    s = html.unescape(s)
    s = re.sub(r"[ \t\r\f\v]+", " ", s)
    s = re.sub(r"\n\s*\n+", "\n", s)
    return s.strip()
for name, zn, entry in PAGES:
    path = os.path.join(HELPDIR, zn)
    with zipfile.ZipFile(path) as z:
        raw = z.read(entry)
    txt = raw.decode("utf-8", "ignore")
    title = re.search(r"(?is)<title>(.*?)</title>", txt)
    title = html.unescape(re.sub(r"<[^>]+>", "", title.group(1))).strip() if title else name
    body = strip_html(txt)
    outpath = os.path.join(OUT, name + ".txt")
    with open(outpath, "w", encoding="utf-8") as f:
        f.write("TITLE: " + title + "\nSOURCE: " + zn + " :: " + entry + "\n\n" + body)
    print(name, "|", title, "|", len(body), "chars")
