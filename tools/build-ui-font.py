"""Rebuild PumpOffice.ttf using Pillow, fontTools and the lucide-static 0.468.0 font directory.

Usage: python tools/build-ui-font.py path/to/lucide-static/font
The source Vazirmatn face and distribution notices are in the app's Assets directory.
"""
import argparse
from pathlib import Path
import re

from PIL import Image, ImageDraw, ImageFont
from fontTools.pens.transformPen import TransformPen
from fontTools.pens.ttGlyphPen import TTGlyphPen
from fontTools.ttLib import TTFont
from fontTools.ttLib.tables._c_m_a_p import CmapSubtable


SYMBOLS = """
✅=circle-check ❌=circle-x ⛽=fuel 🟤=droplet ⚠=triangle-alert 🔒=lock-keyhole
📋=clipboard 🛢=cylinder 🧾=receipt 🗑=trash-2 💵=banknote 🔴=circle-x
⏳=hourglass 📄=file-text 🟢=circle-check ✕=x 🔍=search 📝=notebook-pen
➕=plus 🕘=clock-9 📅=calendar-days ⛔=circle-minus 💸=banknote 🌙=moon
📈=trending-up ✔=check 💾=save 📤=upload ☀=sun 📲=smartphone
🔄=refresh-cw 👤=user-round 🗂=folders 💰=wallet 📉=trending-down 🎤=mic
✏=pencil 🔔=bell 🖨=printer 🧪=flask-conical 👁=eye 📦=package
🏦=landmark 🛒=shopping-cart 👥=users-round 🟡=circle-alert 🧮=calculator 🌐=globe
🔓=lock-keyhole-open ✓=check 📊=chart-column 🔑=key-round 🚚=truck 🌡=thermometer
📏=ruler 💱=arrow-left-right ⌨=keyboard 👷=hard-hat 📁=folder 🆕=square-plus
🛟=life-buoy 🏢=building-2 🚫=ban ⚪=circle 💧=droplet ☰=menu
⏰=alarm-clock 💎=gem 📂=folder-open 👉=arrow-left 💬=message-square 👋=hand
🔕=bell-off 🔁=repeat-2 🏭=factory 🤖=bot 📞=phone 🗓=calendar
🔐=lock-keyhole 📑=files 🏛=landmark 💡=lightbulb 📣=megaphone 📸=camera
⚖=scale 🚀=rocket 🏷=tag ♻=recycle 📥=download ✍=signature
🔢=list-ordered 📱=smartphone 🍎=apple 🚧=construction 📨=mail-open 🩺=stethoscope
🛡=shield 📆=calendar-check ➖=minus 🎁=gift 🙈=eye-off 💨=wind
⏱=timer ⏹=square 🎥=video 📷=camera 🗄=archive ⚙=settings-2
📚=library-big 🎯=target ☁=cloud 📒=notebook 🪪=contact-round 🚗=car
📌=pin 🟣=circle-dot 💳=credit-card 🕒=clock-3 🗒=notepad-text ☑=square-check
🔃=rotate-cw 🔀=shuffle 🅰=type 📃=scroll-text 📐=drafting-compass 🎨=palette
🌫=cloud-fog 🔗=link 📖=book-open 🛤=route 🔸=diamond 🏆=trophy
🚨=siren ⏸=pause ⌛=hourglass 🖥=monitor 💿=disc ⟳=rotate-cw
🗃=archive 📎=paperclip ➤=send 🖼=image 💹=chart-no-axes-combined 💲=dollar-sign
🎉=party-popper 🐞=bug ➡=arrow-right 🧑=user-round 💼=briefcase-business 🗜=archive-restore
☐=square ✖=x 🔵=circle-dot 🔶=diamond 🔽=chevron-down 🔼=chevron-up
🛠=wrench ⚡=zap 🗺=map 📍=map-pin 🆔=contact ✉=mail
📨=mail-open 📧=mail 🔥=flame 📹=video 🗣=speech 🌍=earth
⬇=arrow-down ⬆=arrow-up ✨=sparkles ⭐=star 🏠=house 🔧=wrench
"""


def build(lucide_dir):
    assets = Path(__file__).resolve().parents[1] / "native/PumpYaqobi.App/Assets"
    face = TTFont(assets / "Vazirmatn.ttf", recalcTimestamp=False)
    icons = TTFont(lucide_dir / "lucide.ttf")
    css = (lucide_dir / "lucide.css").read_text(encoding="utf8")
    codes = dict(re.findall(r'\.icon-([\w-]+):before\s*\{\s*content:\s*"\\([0-9a-f]+)"', css))
    units = face["head"].unitsPerEm
    scale = units * 0.89 / icons["head"].unitsPerEm
    outlines = icons.getGlyphSet()
    icon_map = icons.getBestCmap()
    symbols = {}

    for pair in SYMBOLS.split():
        symbol, icon = pair.split("=")
        name = "ui." + icon
        symbols[ord(symbol)] = name
        if name in face["glyf"]:
            continue
        pen = TTGlyphPen(None)
        transform = (scale, 0, 0, scale, units * 0.05, -units * 0.08)
        outlines[icon_map[int(codes[icon], 16)]].draw(TransformPen(pen, transform))
        glyph = pen.glyph()
        face["glyf"][name] = glyph
        glyph.recalcBounds(face["glyf"])
        face["hmtx"][name] = (units, glyph.xMin)

    tables = face["cmap"].tables
    if not any(table.format == 12 for table in tables):
        table = CmapSubtable.newSubtable(12)
        table.platformID, table.platEncID, table.language = 3, 10, 0
        table.cmap = dict(face.getBestCmap())
        tables.append(table)
    for table in tables:
        if table.isUnicode() and table.format in (4, 12):
            table.cmap.update({code: name for code, name in symbols.items()
                               if table.format == 12 or code < 0x10000})

    variations = CmapSubtable.newSubtable(14)
    variations.platformID, variations.platEncID, variations.language = 0, 5, 0
    variations.cmap = {}
    variations.uvsDict = {selector: [(code, None) for code in sorted(symbols)]
                          for selector in (0xFE0E, 0xFE0F)}
    tables.append(variations)

    names = {1: "Pump Office", 2: "Regular", 3: "PumpOffice-Regular-1",
             4: "Pump Office Regular", 6: "PumpOffice-Regular", 16: "Pump Office", 17: "Regular"}
    for record in face["name"].names:
        if record.nameID in names:
            record.string = names[record.nameID].encode(record.getEncoding())
    face.save(assets / "PumpOffice.ttf")

    # Use the same fuel-pump outline in the taskbar, splash and window title.
    mark = Image.new("RGBA", (1024, 1024))
    draw = ImageDraw.Draw(mark)
    draw.rounded_rectangle((0, 0, 1023, 1023), radius=215, fill="#2058BC")
    font = ImageFont.truetype(str(assets / "PumpOffice.ttf"), 800)
    left, top, right, bottom = draw.textbbox((0, 0), "⛽", font=font)
    draw.text(((1024 - right - left) / 2, (1024 - bottom - top) / 2),
              "⛽", font=font, fill="#F7FAFF")
    mark.resize((512, 512), Image.Resampling.LANCZOS).save(assets / "pump-mark.png")
    mark.save(assets / "app.ico", sizes=[(n, n) for n in (16, 24, 32, 48, 64, 128, 256)])


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("lucide_dir", type=Path)
    build(parser.parse_args().lucide_dir)
