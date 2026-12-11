#!/usr/bin/env python3
"""Спрайты Растара (решение автора 2026-12-04): арт «Pathogen» CMU14 (RuCM, CC-BY-SA-3.0, из cm13),
перекрашенный в растительную гамму — мох, кора, цветки и пыльца.

Источник: https://github.com/flex5hybrid/RussianCM
  Content.CMU/Resources/Textures/CMU14

Запуск:
  python3 Tools/_DarkestHour/rastar/build.py <путь к .../Textures/CMU14>
  python3 Tools/_DarkestHour/rastar/build.py <CMU14> --only doors,wall_weeds,nest
"""
import colorsys, json, os, random, shutil, sys, zlib
from PIL import Image

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import overgrow  # noqa: E402

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__)))))
OUT = os.path.join(ROOT, "Resources/Textures/_DarkestHour/Rastar")
COPYRIGHT = ("Recolored for The Darkest Hour (Rastar) from CMU14 / RuCM Pathogen sprites, "
             "originally from cm13 https://github.com/realforest2001/forest-cm13")


def px(r, g, b, a):
    if a == 0:
        return (r, g, b, a)
    h, l, s = colorsys.rgb_to_hls(r / 255, g / 255, b / 255)
    hd = h * 360
    if s > 0.25 and (hd < 25 or hd > 300):  # бордовые акценты -> цветки
        nh, ns, nl = (320 if l < 0.45 else 335) / 360, min(1, s * 1.15), min(0.85, l * 1.25)
    elif s > 0.35 and 40 < hd < 160:  # кислотно-зелёное -> пыльца
        nh, ns, nl = 55 / 360, s, l
    elif l > 0.9:  # самые светлые блики -> кремовые лепестки
        nh, ns, nl = 50 / 360, 0.75, 0.82
    elif l > 0.84:  # блики -> розовые лепестки
        nh, ns, nl = 330 / 360, 0.6, 0.72
    elif l > 0.6:  # кость -> светлый мох
        nh, ns, nl = 95 / 360, 0.32, 0.55 + (l - 0.6) * 0.6
    elif l > 0.3:  # серое -> мох
        nh, ns, nl = 85 / 360, 0.38, l * 0.95
    else:  # тёмное -> кора
        nh, ns, nl = 30 / 360, 0.35, l * 0.9
    r2, g2, b2 = colorsys.hls_to_rgb(nh, nl, ns)
    return (int(r2 * 255), int(g2 * 255), int(b2 * 255), a)


def recolor(im):
    im = im.convert("RGBA")
    im.putdata([px(*p) for p in im.getdata()])
    return im


FLOWERS = [((236, 120, 170), (250, 220, 120)), ((250, 240, 200), (240, 190, 60)), ((190, 120, 230), (250, 230, 140))]


def sprinkle(im, seed, count):
    """Мелкие цветки «плюсом» на непрозрачных пикселях (для статичных клеток покрова)."""
    rnd = random.Random(seed)
    w, h = im.size
    p = im.load()
    for _ in range(count):
        for _try in range(20):
            x, y = rnd.randrange(1, w - 1), rnd.randrange(1, h - 1)
            if p[x, y][3] > 0 and p[x - 1, y][3] > 0 and p[x + 1, y][3] > 0:
                petal, core = rnd.choice(FLOWERS)
                for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1)):
                    if p[x + dx, y + dy][3] > 0:
                        p[x + dx, y + dy] = petal + (255,)
                p[x, y] = core + (255,)
                break
    return im


def build(src_rsi, dst_name, states, sprinkle_count=0):
    """states: список (имя в источнике, имя у нас)."""
    meta = json.load(open(os.path.join(src_rsi, "meta.json")))
    by_name = {s["name"]: s for s in meta["states"]}
    dst = os.path.join(OUT, dst_name + ".rsi")
    if os.path.isdir(dst):
        shutil.rmtree(dst)
    os.makedirs(dst)
    out_states = []
    for i, (src, name) in enumerate(states):
        st = dict(by_name[src])
        st["name"] = name
        im = recolor(Image.open(os.path.join(src_rsi, src + ".png")))
        if sprinkle_count:
            im = sprinkle(im, zlib.crc32(name.encode()) ^ i, sprinkle_count)
        im.save(os.path.join(dst, name + ".png"))
        out_states.append(st)
    json.dump({"version": 1, "license": "CC-BY-SA-3.0", "copyright": COPYRIGHT, "size": meta["size"],
               "states": out_states}, open(os.path.join(dst, "meta.json"), "w"), indent=2, ensure_ascii=False)


def build_doors(cmu):
    """Биологическая дверь: Pathogen mycelium door из Effects/pathogen_effects.rsi (RuCM CMU14XenoMyceliumDoor)."""
    effects = os.path.join(cmu, "Effects/pathogen_effects.rsi")
    build(effects, "door", [
        ("mycelium", "closed"),
        ("myceliumopen", "open"),
        ("myceliumopening", "opening"),
        ("myceliumclosing", "closing"),
    ])


def build_wall_weeds(cmu):
    """Наросты на стенах: weedwall* из pathogen_weeds.rsi (RuCM CMU14XenoMyceliumWeedsWall)."""
    weeds = os.path.join(cmu, "Structures/Xeno/Pathogen/pathogen_weeds.rsi")
    build(weeds, "wall_weeds",
          [("weedwall", "weedwall")] + [("weedwall%d" % i, "weedwall%d" % i) for i in range(8)])


def build_nest(cmu):
    """Гнездо на стенном наросте: nest_overlay из pathogen_effects.rsi (RuCM CMU14XenoMyceliumNest)."""
    effects = os.path.join(cmu, "Effects/pathogen_effects.rsi")
    build(effects, "nest", [("nest_overlay", "nest_overlay")])


def build_all(cmu):
    mobs = os.path.join(cmu, "Mobs/Xenonids/Pathogen")
    structs = os.path.join(cmu, "Structures/Xeno/Pathogen")
    mob_states = ["alive", "running", "dead", "crit", "sleeping"]
    for src, dst in (("brute", "ram"), ("neomorph", "hunter"), ("conditor", "sprayer"), ("haze", "sporebearer")):
        build(os.path.join(mobs, src + ".rsi"), dst, [(s, s) for s in mob_states])
        # Обрастание (одобрено автором 2026-12-04): кора, мох, корни, мицелий, цветки — поверх перекраски.
        overgrow.overgrow_rsi(os.path.join(OUT, dst + ".rsi"), dst)
    build(os.path.join(mobs, "overmind.rsi"), "mind",
          [("overmind_eye", "eye"), ("overmind_manifested", "manifested")])
    random.seed(1)
    # cover.node = weednode — силуэт для DHRastarNode (не pylon из structures64).
    build(os.path.join(structs, "pathogen_weeds.rsi"), "cover",
          [("weed%d" % i, "cover%d" % i) for i in range(16)] + [("weednode", "node")], sprinkle_count=2)
    build_wall_weeds(cmu)
    build_nest(cmu)
    build(os.path.join(structs, "mycelium_wall.rsi"), "membrane",
          [(s, s) for s in ["mycelium"] + ["mycelium%d" % i for i in range(8)] + ["membrane"] +
           ["membrane%d" % i for i in range(8)]])
    build_doors(cmu)
    # structures.node остаётся pylon только для обратной совместимости мета; прототип узла берёт cover/node.
    build(os.path.join(structs, "pathogen_structures64x64.rsi"), "structures",
          [("pathogen_core", "core"), ("pylon", "node"), ("sporecaster", "sporangium"),
           ("sporecaster_underlay", "sporangium_underlay"), ("recovery", "processor"),
           ("recovery_plasma", "processor_active")])
    build(os.path.join(structs, "spore_sac.rsi"), "spore_sac", [("open", "open"), ("closed", "closed")])
    build(os.path.join(cmu, "Effects/spore_cloud.rsi"), "spore_cloud", [("smoke", "smoke")])
    build(os.path.join(cmu, "Objects/Xeno/Pathogen/pathogen_bloom.rsi"), "bloom",
          [("icon", "icon"), ("equipped-HELMET", "equipped-HELMET")])
    overgrow.bloom_rsi(os.path.join(OUT, "bloom.rsi"))
    build(os.path.join(cmu, "Actions/actions_pathogen.rsi"), "actions",
          [("plant_weeds", "node"), ("plant_sac", "sporangium"), ("secrete_resin", "membrane"),
           ("evolve", "evolve"), ("spore_morph", "processor"), ("heal_xeno", "heal"), ("charge", "charge"),
           ("pounce", "pounce"), ("xeno_spit", "spit"), ("psychic_whisper", "whisper"), ("queen_eye", "core")])


def main():
    if len(sys.argv) < 2:
        print("usage: build.py <CMU14 textures root> [--only doors,wall_weeds,cover,...]", file=sys.stderr)
        print("  CMU14 root = Content.CMU/Resources/Textures/CMU14 from "
              "https://github.com/flex5hybrid/RussianCM", file=sys.stderr)
        sys.exit(2)

    cmu = sys.argv[1]
    only = None
    if len(sys.argv) >= 4 and sys.argv[2] == "--only":
        only = {p.strip() for p in sys.argv[3].split(",") if p.strip()}

    if only is None:
        build_all(cmu)
    else:
        if "doors" in only or "door" in only:
            build_doors(cmu)
        if "wall_weeds" in only or "wall-weeds" in only:
            build_wall_weeds(cmu)
        if "nest" in only or "nests" in only:
            build_nest(cmu)
        if "cover" in only:
            random.seed(1)
            build(os.path.join(cmu, "Structures/Xeno/Pathogen/pathogen_weeds.rsi"), "cover",
                  [("weed%d" % i, "cover%d" % i) for i in range(16)] + [("weednode", "node")],
                  sprinkle_count=2)
        if not only & {"doors", "door", "wall_weeds", "wall-weeds", "cover", "nest", "nests"}:
            print("unknown --only targets:", ", ".join(sorted(only)), file=sys.stderr)
            sys.exit(2)

    print("ok", OUT)


if __name__ == "__main__":
    main()
