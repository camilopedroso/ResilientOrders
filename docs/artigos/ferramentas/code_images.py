"""Troca os blocos de código de um artigo por imagens no tema Dark+.

Uso: python code_images.py <artigo.md> <spec.json> <pasta codigo/NN>
As imagens são as mesmas nas duas línguas: se já existem, só o link é
trocado; o texto alternativo segue a língua do artigo.

O spec é uma lista, um item por bloco, na ordem do artigo:
  {"name": "...", "tab": "...", "desc": "...", "kind": "yaml|csharp|json|http|dockerfile|text"}
"http" é uma requisição do REST Client (a linha do método, depois JSON).
"text" é saída de terminal: sem números de linha e sem cores.
"""
import html
import json
import os
import re
import subprocess
import sys
from pathlib import Path

CHROME = r"C:\Program Files\Google\Chrome\Application\chrome.exe"
REPO = Path(r"Z:\code\ResilientOrders")

article = Path(sys.argv[1]).resolve()
spec = json.loads(Path(sys.argv[2]).read_text(encoding="utf-8"))
english = "/en/" in article.as_posix()
images = Path(sys.argv[3]).resolve()
sources = images / "fontes"
e = html.escape


def span(cls, text):
    return f'<span class="{cls}">{e(text)}</span>'


# ---------------------------------------------------------------- YAML
def yaml_line(line, state):
    indent = len(line) - len(line.lstrip(" "))
    body = line[indent:]
    pad = " " * indent
    if state.get("block") is not None:
        if body and indent > state["block"]:
            return pad + span("s", body)
        state["block"] = None
    if body.startswith("#"):
        return pad + span("c", body)
    out = pad
    if body.startswith("- "):
        out += "- "
        body = body[2:]
    m = re.match(r'^([A-Za-z_][\w./-]*):(\s.*|)$', body)
    if m:
        out += span("k", m.group(1)) + ":"
        value = m.group(2)
        body = value.lstrip(" ")
        out += " " * (len(value) - len(body))
    if body == ">-":
        state["block"] = indent
        return out + span("o", ">-")
    if body.startswith("[") and body.endswith("]"):
        return out + "[" + span("s", body[1:-1]) + "]"
    if body:
        out += span("s", body)
    return out


# ---------------------------------------------------------------- C#
CS_KEYWORDS = set("""abstract as base bool byte char class const decimal
default delegate double enum event explicit extern false float implicit
in int interface internal is long namespace new null object operator out
override params partial private protected public readonly record ref
sbyte sealed short sizeof stackalloc static string struct this true
typeof uint ulong unchecked unsafe ushort using var virtual void volatile
get set init value nameof when async""".split())
CS_CONTROL = set("""if else return await foreach for while do switch
case break continue try catch finally throw yield goto""".split())
CS_TOKEN = re.compile(r'''
    (?P<comment>//.*$)
  | (?P<string>\$?@?"(?:[^"\\]|\\.)*"|'(?:[^'\\]|\\.)')
  | (?P<number>\b\d[\d_]*(?:\.\d+)?[mMdDfFL]?\b)
  | (?P<ident>@?[A-Za-z_]\w*)
  | (?P<other>.)
''', re.X)


def csharp_line(line, state):
    out = []
    tokens = list(CS_TOKEN.finditer(line))
    for i, m in enumerate(tokens):
        kind = m.lastgroup
        text = m.group()
        if kind == "comment":
            out.append(span("c", text))
        elif kind == "string":
            out.append(span("s", text))
        elif kind == "number":
            out.append(span("n", text))
        elif kind == "ident":
            rest = line[m.end():]
            before = line[:m.start()].rstrip()
            prev = state.get("prev")
            if (prev in ("class", "record", "struct", "interface", "enum")
                    or before.endswith("[")):
                # Nome de tipo declarado, ou atributo ([LoggerMessage]).
                out.append(span("t", text))
            elif (prev is not None and prev not in CS_CONTROL
                  and prev not in ("return", "new", "using", "namespace",
                                   "throw", "await", "is", "as", "in")
                  and re.match(r'\s*[,)=;]', rest)
                  and re.match(r'.*[\w?>]$', before)):
                # Declaração: o nome depois do tipo (parâmetro, variável).
                out.append(span("v", text))
            elif text in CS_CONTROL:
                out.append(span("o", text))
            elif text in CS_KEYWORDS:
                out.append(span("k", text))
            elif re.match(r'\s*(<[\w<>, ?]*>)?\s*\(', rest):
                out.append(span("m", text))
            elif before.endswith("."):
                out.append(span("v", text))
            elif text[0].isupper():
                out.append(span("t", text))
            else:
                out.append(span("v", text))
        else:
            out.append(e(text))
        if kind == "ident":
            state["prev"] = text
        elif not text.isspace() and text != "?":
            state["prev"] = None
    state["prev"] = None
    return "".join(out)


# ---------------------------------------------------------------- JSON
JSON_TOKEN = re.compile(r'''
    (?P<key>"(?:[^"\\]|\\.)*"(?=\s*:))
  | (?P<string>"(?:[^"\\]|\\.)*")
  | (?P<number>-?\d+(?:\.\d+)?(?:[eE][+-]?\d+)?)
  | (?P<word>true|false|null)
  | (?P<other>.)
''', re.X)


def json_line(line, state):
    out = []
    for m in JSON_TOKEN.finditer(line):
        cls = {"key": "v", "string": "s", "number": "n",
               "word": "k"}.get(m.lastgroup)
        out.append(span(cls, m.group()) if cls else e(m.group()))
    return "".join(out)


def http_line(line, state):
    """Requisição do REST Client: a linha do método, depois JSON."""
    m = re.match(r'^(GET|POST|PUT|DELETE|PATCH) (\S+)(.*)$', line)
    if m:
        return (span("k", m.group(1)) + " " + span("s", m.group(2))
                + e(m.group(3)))
    return json_line(line, state)


def dockerfile_line(line, state):
    """Dockerfile: comentários em verde, a instrução (COPY, RUN...) em azul."""
    if line.lstrip().startswith("#"):
        return span("c", line)
    m = re.match(r'^([A-Z]+)(\s.*|)$', line)
    if m:
        return span("k", m.group(1)) + e(m.group(2))
    return e(line)


HIGHLIGHT = {"yaml": yaml_line, "csharp": csharp_line, "json": json_line,
             "http": http_line, "dockerfile": dockerfile_line}

# Sem sombra e sem margem desde o 03.4: a imagem é só a janela, cortada
# rente. A sombra era sutil demais para fazer diferença, e qualquer branco
# em volta afasta a legenda do LinkedIn. Para voltar com a sombra, tire o
# comentário /* */ do box-shadow no .win e devolva a margem no .wrap (era
# padding:40px 60px 30px, com a sombra cabendo embaixo).
STYLE = """<html><head><meta charset="utf-8">
<style>
  html,body{margin:0;background:#ffffff;font-family:"Segoe UI",Arial,sans-serif}
  .wrap{padding:0}
  .win{background:#1e1e1e;border-radius:14px;overflow:hidden/*;box-shadow:0 6px 24px rgba(0,0,0,.18)*/}
  .bar{background:#252526;height:46px;display:flex;align-items:center;padding:0 18px;gap:8px}
  .dot{width:13px;height:13px;border-radius:50%}
  .tab{margin-left:18px;color:#ffffff;font-size:16px;background:#1e1e1e;padding:12px 18px;border-top:2px solid #f0a24a}
  pre{margin:0;padding:22px 0;font-family:Consolas,"Cascadia Code",monospace;font-size:20px;line-height:1.55;color:#d4d4d4;counter-reset:l}
  pre span.l{display:block;padding-left:76px;padding-right:28px;position:relative}
  pre span.l::before{counter-increment:l;content:counter(l);position:absolute;left:0;width:52px;text-align:right;color:#6e7681}
  pre span.x{display:block;padding-left:28px;padding-right:28px}
  .k{color:#569cd6}.s{color:#ce9178}.c{color:#6a9955}.o{color:#c586c0}
  .n{color:#b5cea8}.t{color:#4ec9b0}.m{color:#dcdcaa}.v{color:#9cdcfe}
</style></head>
"""


def page(name, tab, lines, kind):
    terminal = kind == "text"
    # A altura exata: 46 (barra) + 44 (respiro do código) e 31 por linha.
    # Sem margem nenhuma: a janela ocupa a imagem inteira.
    height = 90 + 31 * len(lines)
    gutter = 56 if terminal else 104
    # Largura fixa de 1200: o LinkedIn encaixa toda imagem na largura da
    # coluna, e uma imagem mais larga mostra o código com a letra menor que
    # as outras (aconteceu com o painel do total pago, no 03.4).
    # Por isso uma linha que não cabe para o script: quebre-a no artigo.
    width = 1200
    fits = (width - gutter - 20) // 11
    long_lines = [l for l in lines if len(l) > fits]
    if long_lines:
        sys.exit(f"{name}: linhas com mais de {fits} caracteres; "
                 f"quebre-as no artigo:\n" + "\n".join(long_lines))
    state = {}
    if terminal:
        rows = "".join(f'<span class="x">{e(l) or " "}</span>'
                       for l in lines)
    else:
        rows = "".join(
            f'<span class="l">{HIGHLIGHT[kind](l, state) or " "}</span>'
            for l in lines)
    img = (images / f"{name}.png").relative_to(REPO).as_posix()
    src = (sources / f"{name}.html").relative_to(REPO).as_posix()
    what = ("Fonte da imagem", "gerada em escala 2",
                "com as cores do tema Dark+ do VS Code",
                "Para gerar de novo, a partir da raiz do repositório",
            "no Windows, o Chrome fica em")
    head = (
        f"<!doctype html>\n<!--\n"
        f"  {what[0]} {img} ({width}x{height}, {what[1]}), {what[2]}.\n"
        f"  {what[3]}:\n"
        f"    chrome --headless=new --hide-scrollbars "
        f"--force-device-scale-factor=2 --window-size={width},{height} "
        f"--screenshot={img} {src}\n"
        f"  ({what[4]} "
        f"\"C:\\Program Files\\Google\\Chrome\\Application\\chrome.exe\")\n"
        f"-->\n")
    bar = ('<div class="bar"><span class="dot" style="background:#ff5f57">'
           '</span><span class="dot" style="background:#febc2e"></span>'
           '<span class="dot" style="background:#28c840"></span>'
           f'<span class="tab">{e(tab)}</span></div>')
    doc = (head + STYLE + '<body><div class="wrap"><div class="win">\n'
           + bar + "\n<pre>" + rows + "</pre>\n</div></div></body></html>\n")
    return doc, width, height


text = article.read_text(encoding="utf-8")
pattern = re.compile(r"^```(\w*)\n(.*?)^```\n", re.S | re.M)
matches = list(pattern.finditer(text))
assert len(matches) == len(spec), (len(matches), len(spec))
sources.mkdir(parents=True, exist_ok=True)
folder = Path(os.path.relpath(images, article.parent)).as_posix()

for m, item in zip(reversed(matches), reversed(spec)):
    lines = m.group(2).rstrip("\n").split("\n")
    kind = item["kind"]
    doc, width, height = page(item["name"], item["tab"], lines, kind)
    source = sources / f"{item['name']}.html"
    png = images / f"{item['name']}.png"
    if png.exists() and english:
        print(item["name"], "(já existe)")
    else:
      source.write_text(doc, encoding="utf-8", newline="\n")
      subprocess.run(
        [CHROME, "--headless=new", "--hide-scrollbars",
         "--force-device-scale-factor=2", f"--window-size={width},{height}",
         f"--screenshot={images / (item['name'] + '.png')}",
         source.resolve().as_uri()],
        check=True, capture_output=True)
    code = " ".join(l.strip() for l in lines if l.strip())
    if kind == "text":
        sep = ": "
    else:
        sep = ". Code: " if english else ". Código: "
    image = f"![{item['desc']}{sep}{code}]({folder}/{item['name']}.png)\n"
    text = text[:m.start()] + image + text[m.end():]
    print(item["name"], width, height)

article.write_text(text, encoding="utf-8", newline="\n")
