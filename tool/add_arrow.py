# Шрифт Roboto для снимков не содержит стрелку: копируем её из DejaVu.
import os
from fontTools.ttLib import TTFont

base = os.environ['FLUTTER_ROOT'] + '/bin/cache/artifacts/material_fonts/'
donor = TTFont('/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf')
source = donor.getBestCmap()[0x2192]
for name in ['Roboto-Regular.ttf', 'Roboto-Medium.ttf', 'Roboto-Bold.ttf']:
    font = TTFont(base + name)
    glyph = donor['glyf'][source]
    glyph.expand(donor['glyf'])
    font['glyf']['arrowright_shot'] = glyph
    font['hmtx']['arrowright_shot'] = donor['hmtx'][source]
    for table in font['cmap'].tables:
        if table.isUnicode():
            table.cmap[0x2192] = 'arrowright_shot'
    font.save(base + name)
