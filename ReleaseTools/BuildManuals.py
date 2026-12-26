"""Build searchable English user PDFs using Python's standard library."""
from pathlib import Path
import sys
import textwrap


def pdf_string(value):
    raw = value.encode("cp1252", "replace")
    escaped = bytearray()
    for byte in raw:
        if byte in (40, 41, 92) or not 32 <= byte <= 126:
            escaped.extend(f"\\{byte:03o}".encode("ascii"))
        else:
            escaped.append(byte)
    return b"(" + escaped + b")"


def build(source, output, version):
    lines = source.read_text(encoding="utf-8-sig").splitlines()
    title = lines.pop(0).removeprefix("# ")
    pages = [[]]
    used = 0
    for line in lines:
        heading = line.startswith("## ")
        text = line.removeprefix("## ") if heading else line
        pieces = textwrap.wrap(text, width=78) or [""]
        block = [(line, 17 if heading else 11, 25 if heading else 17) for line in pieces]
        height = sum(item[2] for item in block)
        if used + height + (34 if heading else 0) > 685:
            pages.append([])
            used = 0
        pages[-1].extend(block)
        used += height

    objects = [b"<< /Type /Catalog /Pages 2 0 R >>", b"", b"<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>",
               b"<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica-Bold /Encoding /WinAnsiEncoding >>"]
    refs = []
    for number, rows in enumerate(pages, 1):
        content = bytearray(b"0.94 0.98 0.98 rg 0 776 595 66 re f\n")

        def text(value, size, y, bold=False):
            content.extend(f"BT 0.05 0.20 0.24 rg /F{2 if bold else 1} {size} Tf 47 {y} Td ".encode("ascii"))
            content.extend(pdf_string(value) + b" Tj ET\n")

        text(f"CODGuard LK  /  VERSION {version}", 9, 816, True)
        text(title, 21, 786, True)
        y = 750
        for value, size, height in rows:
            text(value, size, y, size > 11)
            y -= height
        text(f"Page {number} of {len(pages)}", 9, 39)
        refs.append(len(objects) + 1)
        objects.append(f"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << /Font << /F1 3 0 R /F2 4 0 R >> >> /Contents {len(objects)+2} 0 R >>".encode("ascii"))
        objects.append(f"<< /Length {len(content)} >>\nstream\n".encode("ascii") + content + b"endstream")
    objects[1] = (f"<< /Type /Pages /Count {len(refs)} /Kids [" + " ".join(f"{n} 0 R" for n in refs) + "] >>").encode("ascii")
    data = bytearray(b"%PDF-1.4\n%\xe2\xe3\xcf\xd3\n")
    offsets = [0]
    for index, item in enumerate(objects, 1):
        offsets.append(len(data))
        data.extend(f"{index} 0 obj\n".encode("ascii") + item + b"\nendobj\n")
    xref = len(data)
    data.extend(f"xref\n0 {len(offsets)}\n0000000000 65535 f \n".encode("ascii"))
    for offset in offsets[1:]:
        data.extend(f"{offset:010d} 00000 n \n".encode("ascii"))
    data.extend(f"trailer\n<< /Size {len(offsets)} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n".encode("ascii"))
    output.write_bytes(data)


def main():
    project = Path(__file__).resolve().parent
    output = Path(sys.argv[1]).resolve()
    for name in ("QUICK_START_GUIDE", "USER_MANUAL"):
        build(project / (name + ".md"), output / (name + ".pdf"), sys.argv[2] if len(sys.argv)>2 else "1.1.0")


if __name__ == "__main__":
    main()
