#!/usr/bin/env python3
"""Древо командования «Осады»: узлы (command_tree.yml) и локализация.

Shared skeleton (user OK 2026-12-17): intel → supply → fire → engineering → aviation/air-defence → specials.
ОБТ starter tanks; premium modules via hardpoints (PR #113).
Republic has no aviation — slot 5 is ПВО / spotting (prefs 2026-12-17). Imp/ONC keep aviation.
Faction accents via costs/effects (not rename-only). CP also from intel PCs + Imp/ONC homeworld relays (PR #94).
Запуск из корня репозитория.
"""
CAT = 'dh-supply-category-'
N = []


def n(id, fac, br, tier, slot, cost, key, ru, rud, en, end, **f):
    N.append(dict(id=id, fac=fac, br=br, tier=tier, slot=slot, cost=cost, key=key,
                  ru=ru, rud=rud, en=en, end=end, f=f))


E, R, X = 'Empire', 'Republic', 'Expedition'

# ---------------------------------------------------------------------------
# Branch labels (shared skeleton; Republic swaps aviation → air-defence)
# ---------------------------------------------------------------------------
BR = {
    'intel': ('Разведка', 'Intel'),
    'supply': ('Снабжение', 'Supply'),
    'fire': ('Огневая поддержка', 'Fire support'),
    'engineering': ('Инженерия и укрепления', 'Engineering and fortification'),
    'aviation': ('Авиация и флот', 'Aviation and fleet'),
    'air-defence': ('ПВО и обнаружение', 'Air defence and spotting'),
    'specials': ('Особые средства', 'Specials'),
}
ORDER = ['intel', 'supply', 'fire', 'engineering', 'aviation', 'specials']
ORDER_BY_FAC = {
    E: ORDER,
    R: ['intel', 'supply', 'fire', 'engineering', 'air-defence', 'specials'],
    X: ORDER,
}

# ============================== Empire =====================================
b = 'intel'
n('DHNodeEmpireScanners', E, b, 1, 0, 50, 'scanners',
  'Карманные сканеры', 'Ящик карманных сканеров для отделений. Дешевле через канал СКАТ.',
  'Pocket scanners', 'A crate of pocket scanners for the squads. Cheaper via the SKAT net.',
  unlocks=['pocket-scanners'])
n('DHNodeEmpireSigintDesk', E, b, 1, 1, 70, 'sigint-desk',
  'Стол SIGINT', 'Штабный SIGINT: быстрее разбирают папки и диски — доход очков на 10% выше.',
  'SIGINT desk', 'Staff SIGINT: folders and disks clear faster — command point income 10% higher.',
  incomeBonus=0.10)
n('DHNodeEmpireCamoField', E, b, 2, 0, 110, 'camo-field',
  'Маскировочное поле', 'Генератор маскировочного поля.',
  'Camouflage field', 'A camouflage field generator.',
  requires=['DHNodeEmpireScanners'], unlocks=['camo-generator'])
n('DHNodeEmpireHomeworldLink', E, b, 3, 0, 160, 'homeworld-link',
  'Канал метрополии', 'Доктрина разведки: портативный ретранслятор метрополии кормит штаб — доход ещё на 20%.',
  'Homeworld uplink', 'Intel doctrine: the portable homeworld relay feeds staff — income another 20% higher.',
  requires=['DHNodeEmpireCamoField'], exclusive='empire-intel', incomeBonus=0.20)
n('DHNodeEmpireJamming', E, b, 3, 1, 150, 'jamming',
  'Глушение', 'Доктрина разведки: полевые глушилки связи и сканеров.',
  'Jamming', 'Intel doctrine: field jammers against radios and scanners.',
  requires=['DHNodeEmpireCamoField'], exclusive='empire-intel', unlocks=['em-jammers'])

b = 'supply'
n('DHNodeEmpireDepots', E, b, 1, 0, 80, 'depots',
  'Расширенные склады', 'Склады авианосца принимают больше: потолок запаса в полтора раза выше.',
  'Expanded depots', 'The carrier holds more: stock ceiling half again as high.',
  maxBonus=0.5)
n('DHNodeEmpireFastLift', E, b, 1, 1, 60, 'fast-lift',
  'Скоростной лифт', 'Грузовой лифт поднимается и опускается вдвое быстрее.',
  'High-speed lift', 'The cargo lift rises and lowers twice as fast.',
  elevatorTime=0.5)
n('DHNodeEmpireRepairKits', E, b, 2, 0, 100, 'repair-kits',
  'Ремонт корпуса', 'Ящики аварийных постов, пласталь и термоядерное топливо.',
  'Hull repair', 'Damage-control crates, plasteel and fusion fuel.',
  requires=['DHNodeEmpireDepots'], unlocks=['carrier-repair', 'plasteel', 'fusion-fuel'])
n('DHNodeEmpireEconomy', E, b, 2, 1, 110, 'economy',
  'Штабная экономия', 'Доход очков командования выше на 15%.',
  'Staff economy', 'Command point income is 15% higher.',
  requires=['DHNodeEmpireFastLift'], incomeBonus=0.15)
n('DHNodeEmpireQuartermaster', E, b, 3, 0, 150, 'quartermaster',
  'Интендантство', 'Доктрина тыла: пополнение всех разделов на 30% дешевле.',
  'Quartermaster corps', 'Rear doctrine: restocking every supply section costs 30% less.',
  requires=['DHNodeEmpireEconomy'], exclusive='empire-supply', discount=0.3)
n('DHNodeEmpireTrophies', E, b, 3, 1, 150, 'trophies',
  'Трофейные команды', 'Доктрина тыла: трофеи с точек — доход ещё на 25% выше.',
  'Salvage teams', 'Rear doctrine: salvage from points — income another 25% higher.',
  requires=['DHNodeEmpireEconomy'], exclusive='empire-supply', incomeBonus=0.25)
n('DHNodeEmpireReserve', E, b, 4, 0, 220, 'reserve',
  'Стратегический резерв', 'Вершина тыла: склады ещё ×1.5, лифты на 30% быстрее.',
  'Strategic reserve', 'Supply capstone: depots half again as large, lifts 30% faster.',
  requires=['DHNodeEmpireRiver'], requiresAny=['DHNodeEmpireQuartermaster', 'DHNodeEmpireTrophies'],
  maxBonus=0.5, elevatorTime=0.7)

b = 'fire'
n('DHNodeEmpireMortarSpecial', E, b, 1, 0, 60, 'mortar-special',
  'Специальные мины', 'Дымовые, осветительные и зажигательные мины.',
  'Special mortar rounds', 'Smoke, illumination and incendiary mortar rounds.',
  unlocks=['mortar-special'])
n('DHNodeEmpireATGM', E, b, 1, 1, 120, 'atgm',
  'ПТУР', 'Противотанковый ракетный комплекс и ракеты.',
  'ATGM', 'A wire-guided anti-tank missile launcher and missiles.',
  unlocks=['atgm', 'atgm-missiles'])
n('DHNodeEmpireFieldGuns', E, b, 2, 0, 110, 'field-guns',
  'Пехотные пушки', '75-мм пехотные пушки и снаряды.',
  'Infantry guns', '75 mm infantry guns and their shells.',
  requires=['DHNodeEmpireMortarSpecial'], unlocks=['field-gun-75'])
n('DHNodeEmpireTurretShells', E, b, 2, 1, 100, 'turret-shells',
  'Снаряды турелей', '300-мм снаряды для орбитальных и палубных турелей.',
  'Turret shells', '300 mm shells for orbital and deck turrets.',
  requires=['DHNodeEmpireATGM'], unlocks=['shells-300'])
n('DHNodeEmpireBarrage', E, b, 3, 0, 150, 'barrage',
  'Огневой вал', 'Доктрина огня: артиллерия на 40% дешевле в пополнении.',
  'Rolling barrage', 'Fire doctrine: artillery restocks 40% cheaper.',
  requires=['DHNodeEmpireFieldGuns'], exclusive='empire-fire',
  discount=0.4, discountCategory=CAT + 'artillery')
n('DHNodeEmpirePrecisionFire', E, b, 3, 1, 150, 'precision-fire',
  'Точный огонь', 'Доктрина огня: спецснаряды пушек.',
  'Precision fire', 'Fire doctrine: special gun rounds.',
  requires=['DHNodeEmpireFieldGuns'], exclusive='empire-fire', unlocks=['field-gun-75-special'])
n('DHNodeEmpireMainBattery', E, b, 4, 0, 240, 'main-battery',
  'Главный калибр', 'Вершина огня: 570-мм снаряды орбитальной батареи.',
  'Main battery', 'Fire capstone: heavy 570 mm orbital battery shells.',
  requires=['DHNodeEmpireTurretShells', 'DHNodeEmpireRepairKits'],
  requiresAny=['DHNodeEmpireBarrage', 'DHNodeEmpirePrecisionFire'], unlocks=['shells-570'])

b = 'engineering'
n('DHNodeEmpireRiver', E, b, 1, 0, 60, 'river',
  'Переправы и баррикады', 'Понтоны, лодки и складные баррикады.',
  'Crossings and barricades', 'Pontoons, boats and folding barricades.',
  unlocks=['pontoons', 'boats', 'folding-barricades'])
n('DHNodeEmpireSandbags', E, b, 1, 1, 50, 'sandbags',
  'Мешки и проволока', 'Мешки с песком и колючая проволока со складов.',
  'Sandbags and wire', 'Sandbags and barbed wire from the holds.',
  unlocks=['sandbags', 'barbed-wire'])
n('DHNodeEmpireMaterials', E, b, 2, 0, 90, 'materials',
  'Стройматериалы', 'Пласталь для полевых работ (если ещё не открыта ремонтом).',
  'Building materials', 'Plasteel for field works (if not already opened by repair).',
  requires=['DHNodeEmpireRiver'], unlocks=['plasteel'])
n('DHNodeEmpireHeavyWorks', E, b, 3, 0, 150, 'heavy-works',
  'Тяжёлые работы', 'Доктрина инженерии: инженерное снабжение на 40% дешевле, склады ×1.5.',
  'Heavy works', 'Engineering doctrine: engineering restocks 40% cheaper, depots ×1.5.',
  requires=['DHNodeEmpireMaterials'], exclusive='empire-engineering',
  discount=0.4, discountCategory=CAT + 'engineering', maxBonus=0.5)
n('DHNodeEmpireMobileEng', E, b, 3, 1, 140, 'mobile-eng',
  'Мобильная инженерия', 'Доктрина инженерии: лифты вдвое быстрее.',
  'Mobile engineering', 'Engineering doctrine: lifts twice as fast.',
  requires=['DHNodeEmpireMaterials'], exclusive='empire-engineering', elevatorTime=0.5)

b = 'aviation'
n('DHNodeEmpireAircraftMissiles', E, b, 1, 0, 80, 'aircraft-missiles',
  'Ракеты СКАТ', 'ПТУР и ОФ ракеты для штурмовика — канал авиации СКАТ.',
  'SKAT rockets', 'AT and HE rockets for the attack aircraft — SKAT aviation net.',
  unlocks=['aircraft-missiles-at', 'aircraft-missiles-he'])
n('DHNodeEmpireDropTanks', E, b, 1, 1, 50, 'drop-tanks',
  'Подвесные баки', 'ПТБ: дольше в воздухе.',
  'Drop tanks', 'External fuel tanks: longer time in the air.',
  unlocks=['aircraft-drop-tanks'])
n('DHNodeEmpireAircraftBombs', E, b, 2, 0, 110, 'aircraft-bombs',
  'Бомбы', 'Площадные и магниевые бомбы.',
  'Bombs', 'Area and magnesium bombs.',
  requires=['DHNodeEmpireAircraftMissiles'], unlocks=['aircraft-bombs-area', 'aircraft-bombs-magnesium'])
n('DHNodeEmpireFighter', E, b, 2, 1, 130, 'fighter',
  'Истребитель F-5C', 'В ангаре авиалифта — F-5C; в снабжении — контейнеры РЭБ.',
  'F-5C fighter', 'F-5C from the aircraft lift; recon and jam pods in supply.',
  requires=['DHNodeEmpireAircraftMissiles'], equipment=['DHFighterAircraft'], unlocks=['aircraft-pods'])
n('DHNodeEmpireAirAssault', E, b, 3, 0, 150, 'air-assault',
  'Штурмовая авиация', 'Доктрина авиации: пушка, термобар, бетонобойные.',
  'Ground attack', 'Aviation doctrine: cannon pod, thermobaric, bunker busters.',
  requires=['DHNodeEmpireAircraftBombs'], exclusive='empire-aviation',
  unlocks=['aircraft-cannon-pod', 'aircraft-thermobaric', 'aircraft-bunker-busters'])
n('DHNodeEmpireAirPrecision', E, b, 3, 1, 150, 'air-precision',
  'Высокоточное оружие', 'Доктрина авиации: УАБ, ПРР, планирующие кассеты.',
  'Precision weapons', 'Aviation doctrine: guided bombs, ARM, glide clusters.',
  requires=['DHNodeEmpireAircraftBombs'], exclusive='empire-aviation',
  unlocks=['aircraft-guided-bombs', 'aircraft-arm', 'aircraft-glide-cluster'])
n('DHNodeEmpireHeavyFighter', E, b, 4, 1, 250, 'heavy-fighter',
  'Тяжёлый истребитель F-35', 'Вершина авиации СКАТ: F-35 в ангаре.',
  'F-35 heavy fighter', 'SKAT aviation capstone: F-35 in the hangar.',
  requires=['DHNodeEmpireFighter', 'DHNodeEmpireScanners'],
  requiresAny=['DHNodeEmpireAirAssault', 'DHNodeEmpireAirPrecision'],
  equipment=['DHHeavyFighterAircraft'])

b = 'specials'
n('DHNodeEmpireArmor', E, b, 1, 0, 80, 'armor',
  'Бронекомплекты МБ-3Р', 'Два комплекта модульной брони МБ-3Р.',
  'MB-3R armour kits', 'Two MB-3R modular armour kits.',
  unlocks=['armor-mb3r'])
n('DHNodeEmpireHumvee', E, b, 1, 1, 100, 'humvee',
  'Хамви', 'Лёгкая машина с пулемётом в турели.',
  'Humvee', 'A light vehicle with a turret machine gun.',
  unlocks=['humvee'])
n('DHNodeEmpireTank', E, b, 2, 0, 170, 'tank',
  'Обвесы танка',
  'Премиум-модули имперского танка: 30-мм автопушка, огнемёт DRG, ПТУР TOW, гранатомёт, сенсорный блок, форсаж и артиллерийский прицел. Танк в трюме доступен со старта со стоковым орудием, куполом и дымом.',
  'Tank modules',
  'Premium Imperial tank modules: 30 mm autocannon, DRG flamer, TOW, grenade launcher, sensor array, overdrive and artillery sight. The tank itself is available from round start with the stock gun, cupola and smoke.',
  requires=['DHNodeEmpireHumvee'],
  hardpoints=['DHHardpointTankEmpireAutocannon', 'DHHardpointTankEmpireFlamer', 'DHHardpointTankEmpireTOW',
              'DHHardpointTankEmpireGrenadeLauncher', 'DHHardpointTankSensorArray', 'DHHardpointTankOverdrive',
              'DHHardpointTankArtilleryModule'])
n('DHNodeEmpireApcModules', E, b, 2, 2, 100, 'apc-modules',
  'Обвесы БТР',
  'Премиум-модули IM-30: вертикальная пусковая VLS и курсовое орудие вместо коаксиального пулемёта.',
  'APC modules',
  'Premium IM-30 modules: the VLS vertical launcher and the bow gun in place of the coaxial machine gun.',
  requires=['DHNodeEmpireHumvee'],
  hardpoints=['DHHardpointIM30VLS', 'DHHardpointIM30BowGun'])
n('DHNodeEmpireCamo', E, b, 2, 1, 120, 'camo',
  'Модули маскировки', 'Модули маскировки для брони снайперов и разведчиков.',
  'Camouflage modules', 'Camouflage modules for sniper and scout armour.',
  requires=['DHNodeEmpireCamoField'], unlocks=['camo-modules'])
n('DHNodeEmpireBlackQueen', E, b, 3, 0, 180, 'black-queen',
  'Доктрина Чёрной Королевы', 'Удары доктрины: боевые стимуляторы и импланты элиты.',
  'Black Queen doctrine', 'Doctrine strikes: combat stims and elite implants.',
  requires=['DHNodeEmpireArmor'], exclusive='empire-specials',
  unlocks=['combat-stims', 'implants'])
n('DHNodeEmpireHeavyInfantry', E, b, 3, 1, 160, 'heavy-infantry',
  'Тяжёлая пехота', 'Доктрина элиты: «Молотобоец» и протезы.',
  'Heavy infantry', 'Elite doctrine: the Hammerer kit and prosthetics.',
  requires=['DHNodeEmpireArmor'], exclusive='empire-specials',
  unlocks=['armor-molotoboets', 'prosthetics'])

# ============================== Republic ===================================
b = 'intel'
n('DHNodeRepublicScanners', R, b, 1, 0, 60, 'scanners',
  'Карманные сканеры', 'Ящик карманных сканеров для отделений.',
  'Pocket scanners', 'A crate of pocket scanners for the squads.',
  unlocks=['pocket-scanners'])
n('DHNodeRepublicSigint', R, b, 1, 1, 80, 'sigint',
  'Узел SIGINT', 'Гарнизонный SIGINT без канала метрополии: глушилки раньше.',
  'SIGINT node', 'Garrison SIGINT without a homeworld relay: jammers earlier.',
  unlocks=['em-jammers'])
n('DHNodeRepublicCamoField', R, b, 2, 0, 110, 'camo-field',
  'Маскировочное поле', 'Генератор маскировочного поля.',
  'Camouflage field', 'A camouflage field generator.',
  requires=['DHNodeRepublicScanners'], unlocks=['camo-generator'])
n('DHNodeRepublicCamo', R, b, 3, 0, 150, 'camo',
  'Маскировка', 'Доктрина разведки: модули маскировки.',
  'Concealment', 'Intel doctrine: camouflage modules.',
  requires=['DHNodeRepublicCamoField'], exclusive='republic-intel', unlocks=['camo-modules'])
n('DHNodeRepublicJammingNet', R, b, 3, 1, 140, 'jamming-net',
  'Сеть глушения', 'Доктрина разведки: ПВО и РЭБ дешевле на 25%.',
  'Jamming net', 'Intel doctrine: AA and EW restocks 25% cheaper.',
  requires=['DHNodeRepublicCamoField'], exclusive='republic-intel',
  discount=0.25, discountCategory=CAT + 'air-defence')

b = 'supply'
n('DHNodeRepublicDepots', R, b, 1, 0, 80, 'depots',
  'Расширенные склады', 'Склады гарнизона: потолок запаса ×1.5.',
  'Expanded depots', 'Garrison depots: stock ceiling ×1.5.',
  maxBonus=0.5)
n('DHNodeRepublicMedLogistics', R, b, 1, 1, 70, 'med-logistics',
  'Медлогистика', 'Протезы и медснабжение раньше обычного.',
  'Medical logistics', 'Prosthetics and medical stock earlier than usual.',
  unlocks=['prosthetics'])
n('DHNodeRepublicMaterials', R, b, 2, 0, 100, 'materials',
  'Стройматериалы', 'Пласталь и термоядерное топливо.',
  'Building materials', 'Plasteel and fusion fuel.',
  requires=['DHNodeRepublicDepots'], unlocks=['plasteel', 'fusion-fuel'])
n('DHNodeRepublicEconomy', R, b, 2, 1, 100, 'economy',
  'Тыловое хозяйство', 'Доход очков выше на 15%.',
  'Rear services', 'Command point income 15% higher.',
  requires=['DHNodeRepublicDepots'], incomeBonus=0.15)
n('DHNodeRepublicQuartermaster', R, b, 3, 0, 140, 'quartermaster',
  'Интендантство гарнизона', 'Доктрина тыла: всё снабжение на 30% дешевле.',
  'Garrison quartermaster', 'Rear doctrine: all restocks 30% cheaper.',
  requires=['DHNodeRepublicEconomy'], exclusive='republic-supply', discount=0.3)
n('DHNodeRepublicFieldHospital', R, b, 3, 1, 150, 'field-hospital',
  'Полевой госпиталь', 'Доктрина тыла: медицина на 50% дешевле, доход +10%.',
  'Field hospital', 'Rear doctrine: medical restocks 50% cheaper, income +10%.',
  requires=['DHNodeRepublicMedLogistics', 'DHNodeRepublicEconomy'], exclusive='republic-supply',
  discount=0.5, discountCategory=CAT + 'medical', incomeBonus=0.1)
n('DHNodeRepublicWarEconomy', R, b, 4, 0, 200, 'war-economy',
  'Военная экономика', 'Вершина тыла: доход ещё +20%.',
  'War economy', 'Supply capstone: income another +20%.',
  requires=['DHNodeRepublicEconomy'],
  requiresAny=['DHNodeRepublicQuartermaster', 'DHNodeRepublicFieldHospital'], incomeBonus=0.2)

b = 'fire'
n('DHNodeRepublicMortarSpecial', R, b, 1, 0, 60, 'mortar-special',
  'Специальные мины', 'Дымовые, осветительные и зажигательные мины.',
  'Special mortar rounds', 'Smoke, illumination and incendiary mortar rounds.',
  unlocks=['mortar-special'])
n('DHNodeRepublicATGM', R, b, 1, 1, 120, 'atgm',
  'ПТУР', 'Противотанковый ракетный комплекс и ракеты.',
  'ATGM', 'A wire-guided anti-tank missile launcher and missiles.',
  unlocks=['atgm', 'atgm-missiles'])
n('DHNodeRepublicFieldGuns', R, b, 2, 0, 110, 'field-guns',
  'Пехотные пушки', '90-мм пехотные пушки и снаряды.',
  'Infantry guns', '90 mm infantry guns and their shells.',
  requires=['DHNodeRepublicMortarSpecial'], unlocks=['field-gun-90'])
n('DHNodeRepublicBarrage', R, b, 3, 0, 150, 'barrage',
  'Огневой вал', 'Доктрина огня: артиллерия на 40% дешевле.',
  'Rolling barrage', 'Fire doctrine: artillery restocks 40% cheaper.',
  requires=['DHNodeRepublicFieldGuns'], exclusive='republic-fire',
  discount=0.4, discountCategory=CAT + 'artillery')
n('DHNodeRepublicAntiTank', R, b, 3, 1, 150, 'anti-tank',
  'Противотанковая оборона', 'Доктрина огня: спецснаряды 90-мм.',
  'Anti-tank defence', 'Fire doctrine: special 90 mm rounds.',
  requires=['DHNodeRepublicFieldGuns'], exclusive='republic-fire', unlocks=['field-gun-90-special'])
n('DHNodeRepublicHeavyShells', R, b, 4, 0, 240, 'heavy-ao-shells',
  'Тяжёлые снаряды ПКО', 'Вершина огня: 700-мм снаряды противоорбитальных орудий.',
  'Heavy anti-orbital shells', 'Fire capstone: 700 mm anti-orbital shells.',
  requires=['DHNodeRepublicMaterials', 'DHNodeRepublicManpads'],
  requiresAny=['DHNodeRepublicBarrage', 'DHNodeRepublicAntiTank'], unlocks=['shells-700'])

b = 'engineering'
n('DHNodeRepublicFolding', R, b, 1, 0, 55, 'folding',
  'Складные баррикады', 'Складные баррикады МБ-6 — каркас FOB.',
  'Folding barricades', 'MB-6 folding barricades — the FOB frame.',
  unlocks=['folding-barricades'])
n('DHNodeRepublicSandbags', R, b, 1, 1, 45, 'sandbags',
  'Мешки FOB', 'Мешки с песком и колючая проволока дешевле Imp.',
  'FOB sandbags', 'Sandbags and barbed wire, cheaper than Imperial.',
  unlocks=['sandbags', 'barbed-wire'])
n('DHNodeRepublicRiver', R, b, 2, 0, 60, 'river',
  'Переправы', 'Понтоны и надувные лодки.',
  'Crossings', 'Pontoons and inflatable boats.',
  requires=['DHNodeRepublicFolding'], unlocks=['pontoons', 'boats'])
n('DHNodeRepublicDeepDefence', R, b, 3, 0, 150, 'deep-defence',
  'Глубокая оборона', 'Доктрина укреплений: склады ×1.5, инженерия −50%.',
  'Defence in depth', 'Fortification doctrine: depots ×1.5, engineering −50%.',
  requires=['DHNodeRepublicMaterials'], exclusive='republic-engineering',
  maxBonus=0.5, discount=0.5, discountCategory=CAT + 'engineering')
n('DHNodeRepublicMobileDefence', R, b, 3, 1, 150, 'mobile-defence',
  'Мобильная оборона', 'Доктрина укреплений: лифты ×2, техника −30%.',
  'Mobile defence', 'Fortification doctrine: lifts ×2, vehicles −30%.',
  requires=['DHNodeRepublicMaterials'], exclusive='republic-engineering',
  elevatorTime=0.5, discount=0.3, discountCategory=CAT + 'vehicles')

# Республика без авиации: слот «авиация» → ПВО, ПЗРК и обнаружение воздушных целей.
b = 'air-defence'
n('DHNodeRepublicManpads', R, b, 1, 0, 100, 'manpads',
  'ПЗРК', 'Переносные зенитные ракетные комплексы и ракеты — щит FOB.',
  'MANPADS', 'Man-portable air-defence launchers and missiles — the FOB shield.',
  unlocks=['manpads', 'manpads-missiles'])
n('DHNodeRepublicAirSpotting', R, b, 1, 1, 70, 'air-spotting',
  'Воздушное наблюдение', 'Бинокли, сигнальные гранаты и карманные сканеры для засечки авиации противника.',
  'Air spotting', 'Binoculars, signal grenades and pocket scanners to mark enemy aircraft.',
  unlocks=['air-spotters'])
n('DHNodeRepublicFlakAmmo', R, b, 2, 0, 90, 'flak-ammo',
  'Боезапас зениток', 'Ящики 30-мм зенитных снарядов для спаренных установок.',
  'Flak ammunition', '30 mm flak crates for twin anti-aircraft mounts.',
  requires=['DHNodeRepublicManpads'], unlocks=['flak-30'])
n('DHNodeRepublicInterceptors', R, b, 2, 1, 100, 'interceptors',
  'Ракеты-перехватчики', 'Ракеты для шахт и точечной обороны против снарядов и носителей.',
  'Interceptor missiles', 'Missiles for silos and point defence against shells and carriers.',
  requires=['DHNodeRepublicManpads'], unlocks=['interceptor-missiles'])
n('DHNodeRepublicLayeredAD', R, b, 3, 0, 150, 'layered-ad',
  'Эшелонированная ПВО', 'Доктрина ПВО: пополнение ПВО на 40% дешевле.',
  'Layered air defence', 'AD doctrine: air-defence restocks 40% cheaper.',
  requires=['DHNodeRepublicFlakAmmo'], exclusive='republic-ad',
  discount=0.4, discountCategory=CAT + 'air-defence')
n('DHNodeRepublicOrbitalShield', R, b, 3, 1, 150, 'orbital-shield',
  'Орбитальный щит', 'Доктрина ПВО: пополнение ПКО на 40% дешевле.',
  'Orbital shield', 'AD doctrine: anti-orbital restocks 40% cheaper.',
  requires=['DHNodeRepublicFlakAmmo'], exclusive='republic-ad',
  discount=0.4, discountCategory=CAT + 'anti-orbital')
n('DHNodeRepublicFlakDepots', R, b, 4, 0, 180, 'flak-depots',
  'Зенитные склады', 'Вершина ПВО: пополнение ПВО ещё −40%.',
  'Flak depots', 'AD capstone: AA restocks another 40% cheaper.',
  requires=['DHNodeRepublicAirSpotting'],
  requiresAny=['DHNodeRepublicLayeredAD', 'DHNodeRepublicOrbitalShield'],
  discount=0.4, discountCategory=CAT + 'air-defence')

b = 'specials'
n('DHNodeRepublicArmor', R, b, 1, 0, 70, 'armor',
  'Бронекомплекты МБ-3Р', 'Два комплекта модульной брони МБ-3Р.',
  'MB-3R armour kits', 'Two MB-3R modular armour kits.',
  unlocks=['armor-mb3r'])
n('DHNodeRepublicHumvee', R, b, 1, 1, 100, 'humvee',
  'Хамви', 'Лёгкая машина с пулемётом в турели.',
  'Humvee', 'A light vehicle with a turret machine gun.',
  unlocks=['humvee'])
n('DHNodeRepublicTank', R, b, 2, 0, 160, 'tank',
  'Обвесы танка',
  'Премиум-модули танков Республики: рельсотрон, ПТУР HJ-35, сенсорный блок, форсаж и артиллерийский прицел. Танк в трюме доступен со старта со стоковым орудием, коаксом и дымом.',
  'Tank modules',
  'Premium Republic tank modules: railgun, HJ-35 ATGM, sensor array, overdrive and artillery sight. The tank itself is available from round start with the stock gun, coax and smoke.',
  requires=['DHNodeRepublicHumvee'],
  hardpoints=['DHHardpointTankRepublicRailgun', 'DHHardpointTankRepublicHJ35', 'DHHardpointTankSensorArray',
              'DHHardpointTankOverdrive', 'DHHardpointTankArtilleryModule'])
n('DHNodeRepublicApcModules', R, b, 2, 1, 100, 'apc-modules',
  'Обвесы БТР',
  'Премиум-модули RAM-45: миниган и курсовой ПТУР HJ-35 вместо штатных орудий.',
  'APC modules',
  'Premium RAM-45 modules: the rotary machine gun and the hull HJ-35 launcher in place of the stock guns.',
  requires=['DHNodeRepublicHumvee'],
  hardpoints=['DHHardpointRAM45Minigun', 'DHHardpointRAM45HJ35'])
n('DHNodeRepublicHeavyInfantry', R, b, 3, 0, 150, 'heavy-infantry',
  'Тяжёлая пехота гарнизона', 'Доктрина гарнизона: «Молотобоец» и импланты.',
  'Garrison heavy infantry', 'Garrison doctrine: Hammerer kit and implants.',
  requires=['DHNodeRepublicArmor', 'DHNodeRepublicMedLogistics'], exclusive='republic-specials',
  unlocks=['armor-molotoboets', 'implants'])
n('DHNodeRepublicHoldFast', R, b, 3, 1, 150, 'hold-fast',
  'Держать позицию', 'Доктрина гарнизона: склады ×1.5, медицина −30%.',
  'Hold fast', 'Garrison doctrine: depots ×1.5, medical −30%.',
  requires=['DHNodeRepublicArmor'], exclusive='republic-specials',
  maxBonus=0.5, discount=0.3, discountCategory=CAT + 'medical')

# ============================== Expedition (ONC) ============================
b = 'intel'
n('DHNodeExpeditionScanners', X, b, 1, 0, 55, 'scanners',
  'Полевые брошюры', 'Брошюры навыков для автономных групп.',
  'Field pamphlets', 'Skill pamphlets for autonomous teams.',
  unlocks=['pamphlets'])
n('DHNodeExpeditionRelay', X, b, 1, 1, 75, 'relay',
  'Полевой ретранслятор', 'Портативный ретранслятор метрополии ОНК — доход +10%.',
  'Field relay', 'Portable ONC homeworld relay — income +10%.',
  incomeBonus=0.10)
n('DHNodeExpeditionBioScan', X, b, 2, 0, 100, 'bio-scan',
  'Биосканирование', 'Обвесы и сканеры против биомассы.',
  'Bio-scan', 'Attachments and scanners against biomass.',
  requires=['DHNodeExpeditionScanners'], unlocks=['attachments'])
n('DHNodeExpeditionHunt', X, b, 3, 0, 145, 'hunt',
  'Охота', 'Доктрина разведки: винтовки и барабаны RAS.',
  'Hunt', 'Intel doctrine: rifles and RAS drums.',
  requires=['DHNodeExpeditionBioScan'], exclusive='expedition-intel',
  unlocks=['rifles', 'ras-drums'])
n('DHNodeExpeditionDisrupt', X, b, 3, 1, 145, 'disrupt',
  'Срыв', 'Доктрина разведки: CBRN-комплекты и глушение поля.',
  'Disrupt', 'Intel doctrine: CBRN kits and field disruption.',
  requires=['DHNodeExpeditionBioScan'], exclusive='expedition-intel', unlocks=['cbrn'])

b = 'supply'
n('DHNodeExpeditionDepots', X, b, 1, 0, 75, 'depots',
  'Полевые склады', 'Автономные склады корпуса: потолок ×1.5.',
  'Field depots', 'Corps field depots: ceiling ×1.5.',
  maxBonus=0.5)
n('DHNodeExpeditionChronite', X, b, 1, 1, 85, 'chronite',
  'Ячейки хронита', 'Хронит как ресурс экспедиции — ячейки для накопителей.',
  'Chronite cells', 'Chronite as expedition resource — cells for accumulators.',
  unlocks=['chronite-cells'])
n('DHNodeExpeditionFastLift', X, b, 2, 0, 55, 'fast-lift',
  'Скоростной лифт', 'Лифт вдвое быстрее — автономия на поле.',
  'High-speed lift', 'Lift twice as fast — field autonomy.',
  requires=['DHNodeExpeditionDepots'], elevatorTime=0.5)
n('DHNodeExpeditionEconomy', X, b, 2, 1, 105, 'economy',
  'Полевой учёт', 'Доход очков +15%.',
  'Field accounting', 'Command point income +15%.',
  requires=['DHNodeExpeditionFastLift'], incomeBonus=0.15)
n('DHNodeExpeditionQuartermaster', X, b, 3, 0, 145, 'quartermaster',
  'Интендант корпуса', 'Доктрина тыла: всё снабжение −30%.',
  'Corps quartermaster', 'Rear doctrine: all restocks −30%.',
  requires=['DHNodeExpeditionEconomy'], exclusive='expedition-supply', discount=0.3)
n('DHNodeExpeditionSalvage', X, b, 3, 1, 145, 'salvage',
  'Сбор ресурсов', 'Доктрина тыла: трофеи и хронит — доход +25%.',
  'Resource salvage', 'Rear doctrine: salvage and chronite — income +25%.',
  requires=['DHNodeExpeditionEconomy'], exclusive='expedition-supply', incomeBonus=0.25)
n('DHNodeExpeditionReserve', X, b, 4, 0, 210, 'reserve',
  'Экспедиционный резерв', 'Вершина тыла: склады ×1.5, лифты −30% времени.',
  'Expedition reserve', 'Supply capstone: depots ×1.5, lifts 30% faster.',
  requires=['DHNodeExpeditionFortify'],
  requiresAny=['DHNodeExpeditionQuartermaster', 'DHNodeExpeditionSalvage'],
  maxBonus=0.5, elevatorTime=0.7)

b = 'fire'
n('DHNodeExpeditionRAS', X, b, 1, 0, 65, 'ras',
  'Барабаны RAS', 'Барабаны и ленты RAS против Растара.',
  'RAS drums', 'RAS drums and belts against Rastar.',
  unlocks=['ras-drums', 'mg-ammo'])
n('DHNodeExpeditionNapalm', X, b, 1, 1, 75, 'napalm',
  'Напалм', 'Напалм и топливо огнемётов.',
  'Napalm', 'Napalm and flamer fuel.',
  unlocks=['napalm', 'fuel'])
n('DHNodeExpeditionHeavyAmmo', X, b, 2, 0, 105, 'heavy-ammo',
  'Тяжёлые боеприпасы', 'Тяжёлые патроны и гранаты.',
  'Heavy ammo', 'Heavy rounds and grenades.',
  requires=['DHNodeExpeditionRAS'], unlocks=['heavy-ammo', 'grenades'])
n('DHNodeExpeditionOgcTurrets', X, b, 2, 1, 95, 'ogc-turrets',
  'Серые турели ОГК', 'Снаряды и перехватчики для серых турелей корпуса.',
  'Grey OGC turrets', 'Shells and interceptors for grey corps turrets.',
  requires=['DHNodeExpeditionNapalm'], unlocks=['shells-300', 'interceptor-missiles'])
n('DHNodeExpeditionBurn', X, b, 3, 0, 145, 'burn',
  'Выжигание', 'Доктрина огня: боеприпасы −40%.',
  'Burn-out', 'Fire doctrine: ammo restocks −40%.',
  requires=['DHNodeExpeditionHeavyAmmo'], exclusive='expedition-fire',
  discount=0.4, discountCategory=CAT + 'ammo')
n('DHNodeExpeditionBreach', X, b, 3, 1, 145, 'breach',
  'Прорыв', 'Доктрина огня: подрывные заряды.',
  'Breach', 'Fire doctrine: demolition charges.',
  requires=['DHNodeExpeditionHeavyAmmo'], exclusive='expedition-fire', unlocks=['demolition'])
n('DHNodeExpeditionPurge', X, b, 4, 0, 230, 'purge',
  'Зачистка', 'Вершина огня: напалм, топливо и гранаты пакетом.',
  'Purge', 'Fire capstone: napalm, fuel and grenades as a package.',
  requires=['DHNodeExpeditionChronite'],
  requiresAny=['DHNodeExpeditionBurn', 'DHNodeExpeditionBreach'],
  unlocks=['napalm', 'fuel', 'grenades'])

b = 'engineering'
n('DHNodeExpeditionFortify', X, b, 1, 0, 55, 'fortify',
  'Полевые укрепления', 'Фортификация корпуса — быстрее Imp.',
  'Field fortification', 'Corps fortification — faster than Imperial.',
  unlocks=['fortification'])
n('DHNodeExpeditionSteel', X, b, 1, 1, 50, 'steel',
  'Сталь и пласталь', 'Материалы полевого лагеря.',
  'Steel and plasteel', 'Materials for the field camp.',
  unlocks=['steel', 'plasteel'])
n('DHNodeExpeditionAutonomy', X, b, 2, 0, 90, 'autonomy',
  'Полевая автономия', 'Лифт ×2 — меньше зависимости от корабля.',
  'Field autonomy', 'Lift ×2 — less dependence on the ship.',
  requires=['DHNodeExpeditionFortify'], elevatorTime=0.5)
n('DHNodeExpeditionHardCamp', X, b, 3, 0, 140, 'hard-camp',
  'Укреплённый лагерь', 'Доктрина инженерии: инженерия −50%, склады ×1.5.',
  'Hardened camp', 'Engineering doctrine: engineering −50%, depots ×1.5.',
  requires=['DHNodeExpeditionSteel'], exclusive='expedition-engineering',
  discount=0.5, discountCategory=CAT + 'engineering', maxBonus=0.5)
n('DHNodeExpeditionSeize', X, b, 3, 1, 140, 'seize',
  'Захват и удержание', 'Доктрина инженерии: техника −40%, лифт быстрее.',
  'Seize and hold', 'Engineering doctrine: vehicles −40%, faster lift.',
  requires=['DHNodeExpeditionSteel'], exclusive='expedition-engineering',
  discount=0.4, discountCategory=CAT + 'vehicles', elevatorTime=0.7)

b = 'aviation'
n('DHNodeExpeditionAircraftMissiles', X, b, 1, 0, 75, 'aircraft-missiles',
  'Ракеты экспедиции', 'ПТУР и ОФ для штурмовой авиации корпуса.',
  'Expedition rockets', 'AT and HE for corps attack aviation.',
  unlocks=['aircraft-missiles-at', 'aircraft-missiles-he'])
n('DHNodeExpeditionDropTanks', X, b, 1, 1, 45, 'drop-tanks',
  'Подвесные баки', 'ПТБ для дальних вылетов.',
  'Drop tanks', 'External tanks for long sorties.',
  unlocks=['aircraft-drop-tanks'])
n('DHNodeExpeditionAircraftBombs', X, b, 2, 0, 105, 'aircraft-bombs',
  'Бомбы', 'Площадные и магниевые бомбы.',
  'Bombs', 'Area and magnesium bombs.',
  requires=['DHNodeExpeditionAircraftMissiles'], unlocks=['aircraft-bombs-area', 'aircraft-bombs-magnesium'])
n('DHNodeExpeditionFighter', X, b, 2, 1, 125, 'fighter',
  'Истребитель корпуса', 'F-5C и контейнеры РЭБ.',
  'Corps fighter', 'F-5C and EW pods.',
  requires=['DHNodeExpeditionAircraftMissiles'], equipment=['DHFighterAircraft'], unlocks=['aircraft-pods'])
n('DHNodeExpeditionAirAssault', X, b, 3, 0, 145, 'air-assault',
  'Штурмовая авиация', 'Доктрина авиации: пушка, термобар, бетонобойные.',
  'Ground attack', 'Aviation doctrine: cannon, thermobaric, bunker busters.',
  requires=['DHNodeExpeditionAircraftBombs'], exclusive='expedition-aviation',
  unlocks=['aircraft-cannon-pod', 'aircraft-thermobaric', 'aircraft-bunker-busters'])
n('DHNodeExpeditionAirPrecision', X, b, 3, 1, 145, 'air-precision',
  'Точное оружие', 'Доктрина авиации: УАБ, ПРР, кассеты.',
  'Precision weapons', 'Aviation doctrine: guided bombs, ARM, clusters.',
  requires=['DHNodeExpeditionAircraftBombs'], exclusive='expedition-aviation',
  unlocks=['aircraft-guided-bombs', 'aircraft-arm', 'aircraft-glide-cluster'])

b = 'specials'
# Tank + BTR earlier than Imp/Rep: tier 1 / lower cost; tank at T1.
n('DHNodeExpeditionArmor', X, b, 1, 0, 70, 'armor',
  'Броня МБ-4', 'Комплекты МБ-4 / МБ-4Л раньше обычного.',
  'MB-4 armour', 'MB-4 / MB-4L kits earlier than usual.',
  unlocks=['armor-mb4', 'armor-mb4l'])
n('DHNodeExpeditionAfv', X, b, 1, 1, 90, 'afv',
  'Обвесы ОБТ',
  'Брошюры БТР/ОБТ и премиум-модули Colonial MBT: автопушка, огнемёт, миниган LTAAAP, ПТУР, ГЛ, сенсор, форсаж, артприцел и пакеты брони. ОБТ в трюме доступен со старта.',
  'Colonial MBT modules',
  'AFV/MBT pamphlets and premium Colonial MBT modules: autocannon, flamer, LTAAAP minigun, TOW, GL, sensors, overdrive, artillery sight and armour packs. The MBT itself is available from round start.',
  unlocks=['afv-pamphlets', 'colonial-tank'],
  hardpoints=['DHHardpointTankEmpireAutocannon', 'DHHardpointTankExpeditionFlamer', 'DHHardpointTankExpeditionMinigun',
              'DHHardpointTankEmpireTOW', 'DHHardpointTankEmpireGrenadeLauncher', 'DHHardpointTankSensorArray',
              'DHHardpointTankOverdrive', 'DHHardpointTankArtilleryModule', 'DHHardpointTankExpeditionArmorCaustic',
              'DHHardpointTankExpeditionArmorConcussive', 'DHHardpointTankExpeditionArmorPaladin'])
n('DHNodeExpeditionMedical', X, b, 2, 0, 80, 'medical',
  'Полевая хирургия', 'Хирургические наборы и стимуляторы.',
  'Field surgery', 'Surgery kits and combat stims.',
  requires=['DHNodeExpeditionArmor'], unlocks=['surgery', 'combat-stims'])
n('DHNodeExpeditionApcModules', X, b, 2, 1, 90, 'apc-modules',
  'Обвесы БТР',
  'Премиум-модули Colonial APC: грузовой стеллаж, сигнальные ракеты, оптика и форсаж.',
  'Colonial APC modules',
  'Premium Colonial APC modules: freighter rack, flares, optics suite and overdrive.',
  requires=['DHNodeExpeditionAfv'],
  hardpoints=['DHHardpointAPCExpeditionFreight', 'DHHardpointAPCExpeditionFlare',
              'DHHardpointAPCExpeditionOptics', 'DHHardpointAPCExpeditionOverdrive'])
n('DHNodeExpeditionHeavyInfantry', X, b, 3, 0, 145, 'heavy-infantry',
  'Тяжёлая пехота', 'Доктрина десанта: МБ-4Т.',
  'Heavy infantry', 'Landing doctrine: MB-4T.',
  requires=['DHNodeExpeditionAfv'], exclusive='expedition-specials', unlocks=['armor-mb4t'])
n('DHNodeExpeditionAirmobile', X, b, 3, 1, 145, 'airmobile',
  'Аэромобильность', 'Доктрина десанта: техника −50%, лифт быстрее.',
  'Air mobility', 'Landing doctrine: vehicles −50%, faster lift.',
  requires=['DHNodeExpeditionAfv'], exclusive='expedition-specials',
  discount=0.5, discountCategory=CAT + 'vehicles', elevatorTime=0.7)

# ---------------------------------------------------------------------------
ids = {x['id'] for x in N}
for x in N:
    for k in ('requires', 'requiresAny'):
        for r in x['f'].get(k, []):
            assert r in ids, f'{x["id"]} missing {r}'

PRE = {E: 'empire', R: 'republic', X: 'expedition'}
FAC_TITLE = {E: 'Империя', R: 'Республика', X: 'Экспедиционный Корпус ОНК'}


def key(x):
    return f"dh-command-node-{PRE[x['fac']]}-{x['key']}"


out = []
for fac in (E, R, X):
    out.append(f'# --- {FAC_TITLE[fac]} ---\n')
    for br in ORDER_BY_FAC[fac]:
        nodes = [x for x in N if x['fac'] == fac and x['br'] == br]
        if not nodes:
            continue
        out.append(f'# {BR[br][0]}\n')
        for x in nodes:
            L = [
                '- type: dhSupplyNode',
                f"  id: {x['id']}",
                f"  faction: {fac}",
                f"  branch: dh-command-branch-{br}",
                f"  name: {key(x)}",
                f"  description: {key(x)}-desc",
                f"  tier: {x['tier']}",
            ]
            if x['slot']:
                L.append(f"  slot: {x['slot']}")
            L.append(f"  cost: {x['cost']}")
            f = x['f']
            for k in ('requires', 'requiresAny', 'unlocks', 'equipment', 'hardpoints'):
                if f.get(k):
                    L.append(f"  {k}: [ {', '.join(f[k])} ]")
            for k in ('exclusive', 'discountCategory'):
                if f.get(k):
                    L.append(f"  {k}: {f[k]}")
            for k in ('incomeBonus', 'maxBonus', 'elevatorTime', 'discount'):
                if k in f:
                    L.append(f"  {k}: {f[k]}")
            out.append('\n'.join(L) + '\n\n')

nodes = ''.join(out)
p = 'Resources/Prototypes/_DarkestHour/Supply/command_tree.yml'
s = open(p).read()
j = s.index('# --- Компьютеры штаба ---')
# Keep computers section; ensure Expedition console exists after write.
computers = s[j:]
if 'DHComputerCommandTreeExpedition' not in computers:
    computers = computers.rstrip() + '''

- type: entity
  parent: DHComputerCommandTreeBase
  id: DHComputerCommandTreeExpedition
  name: expedition staff computer
  description: The Colonial Expeditionary Corps command spends command points here to develop anti-Rastar supply. Only the command can use it.
  components:
  - type: DHCommandTreeConsole
    faction: Expedition
  - type: AccessReader
    access: [ [ "DHExpeditionCorpsCommand" ] ]
  - type: PointLight
    radius: 1.5
    energy: 1.6
    color: "#5fb0ff"
'''

head = '''# DarkestHour: древо командования «Осады».
# Shared skeleton (2026-12-17): intel → supply → fire → engineering → aviation/air-defence → specials.
# Faction accents via costs/effects (Empire orbital/SKAT/Black Queen; Republic FOB/med/ПВО+ПЗРК;
# ONC chronite/OGC turrets/early AFV). Республика без авиации — слот 5 = ПВО и обнаружение.
# Узлы — DHComputerCommandTree*. 1–2 базовые, 3 — доктрина (exclusive), 4 — вершина.
# unlocks / equipment / hardpoints / incomeBonus / maxBonus / elevatorTime / discount.
# ОБТ со старта у всех сторон; премиум-обвесы танка/БТР — через hardpoints узлов.
# Сгенерировано: Tools/_DarkestHour/supply/gen_tree.py. Код — DHCommandPointsSystem.
# Очки также: POI + сдача intel (CMU/RMC) на DHComputerIntel* или DHHomeworldRelay*
# (Империя/ОНК) — DHIntelSystem (PR #94).

'''
open(p, 'w').write(head + nodes + computers)

ru = ['# Сгенерировано Tools/_DarkestHour/supply/gen_tree.py — правьте там.', '',
      '## Древо командования: общий скелет (2026-12-17)']
en = ['# Generated by Tools/_DarkestHour/supply/gen_tree.py — edit it there.', '',
      '## Command tree: shared skeleton (2026-12-17)']
used_branches = {x['br'] for x in N}
for br, (r, e) in BR.items():
    if br not in used_branches:
        continue
    ru.append(f'dh-command-branch-{br} = {r}')
    en.append(f'dh-command-branch-{br} = {e}')
for x in N:
    ru.append(f"{key(x)} = {x['ru']}")
    ru.append(f"{key(x)}-desc = {x['rud']}")
    en.append(f"{key(x)} = {x['en']}")
    en.append(f"{key(x)}-desc = {x['end']}")
open('Resources/Locale/ru-RU/_DarkestHour/command_tree.ftl', 'w').write('\n'.join(ru) + '\n')
open('Resources/Locale/en-US/_DarkestHour/command_tree.ftl', 'w').write('\n'.join(en) + '\n')
tot = {}
for x in N:
    tot.setdefault(x['fac'], 0)
    tot[x['fac']] += x['cost']
print(tot, len(N))
