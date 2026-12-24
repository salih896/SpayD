"""Uygulamadaki yasal metinlerden sunucunun web sayfalarını üretir (tek kaynak: Resources/Legal). Metin değişince: python Tools/gen_legal.py"""
import html, pathlib
root = pathlib.Path(__file__).resolve().parent.parent
legal, out = root / "GameClient/Assets/Resources/Legal", root / "Server/GameServer/wwwroot"
langs = [("tr", "Türkçe"), ("en", "English"), ("de", "Deutsch"), ("fr", "Français"), ("es", "Español"), ("ru", "Русский"), ("uk", "Українська"), ("ar", "العربية"), ("ja", "日本語"), ("zh", "中文")]
css = "body{font:16px/1.6 system-ui,sans-serif;max-width:44rem;margin:0 auto;padding:1rem;color:#2b1d12;background:#fbf4e8}nav a{margin-right:.8rem;display:inline-block}section{border-top:1px solid #c9b08f;margin-top:2rem;padding-top:1rem}h1{font-size:1.4rem}@media(prefers-color-scheme:dark){body{background:#21160e;color:#f4e8d6}a{color:#ffce8a}}"
for name, page, title in [("privacy", "gizlilik", "Gizlilik / Privacy"), ("terms", "kosullar", "Kullanım koşulları / Terms")]:
    nav = "\n".join(f'<a href="#{c}">{n}</a>' for c, n in langs)
    body = ""
    for c, _ in langs:
        lines = [x.strip() for x in (legal / (name + ("" if c == "tr" else "_" + c) + ".txt")).read_text("utf-8-sig").splitlines() if x.strip()]
        body += f'<section id="{c}" lang="{c}"{" dir=" + chr(34) + "rtl" + chr(34) if c == "ar" else ""}><h1>{html.escape(lines[0])}</h1>' + "".join(f"<p>{html.escape(x)}</p>" for x in lines[1:]) + "</section>\n"
    (out / f"{page}.html").write_text(f'<!DOCTYPE html><html lang="tr"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><title>Köy Savunması: {title}</title><style>{css}</style></head><body><nav>\n{nav}\n</nav>\n{body}<p><a href="/hesap-sil.html">Hesap silme / Delete account</a></p></body></html>\n', "utf-8")
