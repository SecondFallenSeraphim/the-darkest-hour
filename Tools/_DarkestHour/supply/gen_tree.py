#!/usr/bin/env python3
"""Древо командования «Осады»: узлы (command_tree.yml) и их локализация. Запуск из корня репозитория."""
# Генератор древа командования (решение автора 2026-12-03): узлы, локализация.
import re
CAT='dh-supply-category-'
# (id, faction, branch, tier, slot, cost, fields, key, ru_name, ru_desc, en_name, en_desc)
N=[]
def n(id,fac,br,tier,slot,cost,key,ru,rud,en,end,**f):
    N.append(dict(id=id,fac=fac,br=br,tier=tier,slot=slot,cost=cost,key=key,ru=ru,rud=rud,en=en,end=end,f=f))
E,R='Empire','Republic'
# ---------------- Империя ----------------
b='logistics'
n('DHNodeEmpireDepots',E,b,1,0,80,'depots','Расширенные склады','Склады авианосца принимают больше: потолок запаса всех позиций снабжения в полтора раза выше.','Expanded depots','The carrier holds more: the stock ceiling of every supply item is half again as high.',maxBonus=0.5)
n('DHNodeEmpireFastLift',E,b,1,1,60,'fast-lift','Скоростной лифт','Грузовой лифт поднимается и опускается вдвое быстрее.','High-speed lift','The cargo lift rises and lowers twice as fast.',elevatorTime=0.5)
n('DHNodeEmpireRepairKits',E,b,2,0,100,'repair-kits','Ремонт корпуса','Ящики аварийных постов, пласталь и термоядерное топливо: экипаж латает корпус и держит реактор.','Hull repair','Damage-control crates, plasteel and fusion fuel: the crew patches the hull and keeps the reactor going.',requires=['DHNodeEmpireDepots'],unlocks=['carrier-repair','plasteel','fusion-fuel'])
n('DHNodeEmpireEconomy',E,b,2,1,110,'economy','Штабная экономия','Штаб операции учитывает каждую точку: доход очков командования выше на 15%.','Staff economy','The operation staff accounts for every point held: command point income is 15% higher.',requires=['DHNodeEmpireFastLift'],incomeBonus=0.15)
n('DHNodeEmpireQuartermaster',E,b,3,0,150,'quartermaster','Интендантство','Доктрина тыла: пополнение всех разделов снабжения на 30% дешевле.','Quartermaster corps','Rear doctrine: restocking every supply section costs 30% less.',requires=['DHNodeEmpireEconomy'],exclusive='empire-logistics',discount=0.3)
n('DHNodeEmpireTrophies',E,b,3,1,150,'trophies','Трофейные команды','Доктрина тыла: всё, что берут на захваченных точках, идёт в дело — доход очков ещё на 25% выше.','Salvage teams','Rear doctrine: everything taken on captured points is put to use — command point income is another 25% higher.',requires=['DHNodeEmpireEconomy'],exclusive='empire-logistics',incomeBonus=0.25)
n('DHNodeEmpireReserve',E,b,4,0,220,'reserve','Стратегический резерв','Вершина тыла: склады ещё в полтора раза больше, лифты на 30% быстрее. Нужна доктрина тыла и переправы десанта.','Strategic reserve','Rear capstone: depots half again as large, lifts 30% faster. Requires a rear doctrine and the landing force crossings.',requires=['DHNodeEmpireRiver'],requiresAny=['DHNodeEmpireQuartermaster','DHNodeEmpireTrophies'],maxBonus=0.5,elevatorTime=0.7)
b='fire'
n('DHNodeEmpireMortarSpecial',E,b,1,0,60,'mortar-special','Специальные мины','Дымовые, осветительные и зажигательные мины для миномётов.','Special mortar rounds','Smoke, illumination and incendiary rounds for the mortars.',unlocks=['mortar-special'])
n('DHNodeEmpireATGM',E,b,1,1,120,'atgm','ПТУР','Противотанковый ракетный комплекс с управлением по проводу и ракеты к нему.','ATGM','A wire-guided anti-tank missile launcher and missiles for it.',unlocks=['atgm','atgm-missiles'])
n('DHNodeEmpireFieldGuns',E,b,2,0,110,'field-guns','Пехотные пушки','75-мм пехотные пушки и снаряды к ним.','Infantry guns','75 mm infantry guns and their shells.',requires=['DHNodeEmpireMortarSpecial'],unlocks=['field-gun-75'])
n('DHNodeEmpireBarrage',E,b,3,0,150,'barrage','Огневой вал','Доктрина огня: много дешёвых снарядов — пополнение раздела «Артиллерия» на 40% дешевле.','Rolling barrage','Fire doctrine: plenty of cheap shells — restocking the artillery section costs 40% less.',requires=['DHNodeEmpireFieldGuns'],exclusive='empire-fire',discount=0.4,discountCategory=CAT+'artillery')
n('DHNodeEmpirePrecisionFire',E,b,3,1,150,'precision-fire','Точный огонь','Доктрина огня: спецснаряды пушек — дымовые, осветительные, картечь.','Precision fire','Fire doctrine: special gun rounds — smoke, illumination, canister.',requires=['DHNodeEmpireFieldGuns'],exclusive='empire-fire',unlocks=['field-gun-75-special'])
n('DHNodeEmpireMainBattery',E,b,4,0,240,'main-battery','Главный калибр','Вершина огня: тяжёлые 570-мм снаряды орбитальной батареи. Нужна доктрина огня и ремонт корпуса.','Main battery','Fire capstone: heavy 570 mm shells for the orbital battery. Requires a fire doctrine and hull repair.',requires=['DHNodeEmpireRepairKits'],requiresAny=['DHNodeEmpireBarrage','DHNodeEmpirePrecisionFire'],unlocks=['shells-570'])
b='aviation'
n('DHNodeEmpireAircraftMissiles',E,b,1,0,80,'aircraft-missiles','Ракеты','Противотанковые и осколочно-фугасные ракеты для штурмовика.','Rockets','Anti-tank and HE rockets for the attack aircraft.',unlocks=['aircraft-missiles-at','aircraft-missiles-he'])
n('DHNodeEmpireDropTanks',E,b,1,1,50,'drop-tanks','Подвесные баки','Подвесные топливные баки: дольше в воздухе.','Drop tanks','External fuel tanks: longer time in the air.',unlocks=['aircraft-drop-tanks'])
n('DHNodeEmpireAircraftBombs',E,b,2,0,110,'aircraft-bombs','Бомбы','Площадные и магниевые бомбы.','Bombs','Area and magnesium bombs.',requires=['DHNodeEmpireAircraftMissiles'],unlocks=['aircraft-bombs-area','aircraft-bombs-magnesium'])
n('DHNodeEmpireFighter',E,b,2,1,130,'fighter','Истребитель F-5C','В ангаре авиалифта можно поднимать истребитель F-5C; в снабжении — контейнеры разведки и РЭБ.','F-5C fighter','The F-5C fighter can be raised from the aircraft lift hangar; reconnaissance and jamming pods appear in supply.',requires=['DHNodeEmpireAircraftMissiles'],equipment=['DHFighterAircraft'],unlocks=['aircraft-pods'])
n('DHNodeEmpireAirAssault',E,b,3,0,150,'air-assault','Штурмовая авиация','Доктрина авиации: пушечный контейнер, термобарические ракеты, бетонобойные бомбы.','Ground attack','Aviation doctrine: cannon pod, thermobaric missiles, bunker busters.',requires=['DHNodeEmpireAircraftBombs'],exclusive='empire-aviation',unlocks=['aircraft-cannon-pod','aircraft-thermobaric','aircraft-bunker-busters'])
n('DHNodeEmpireAirPrecision',E,b,3,1,150,'air-precision','Высокоточное оружие','Доктрина авиации: управляемые бомбы, противорадиолокационные ракеты, планирующие кассеты.','Precision weapons','Aviation doctrine: guided bombs, anti-radiation missiles, glide cluster bombs.',requires=['DHNodeEmpireAircraftBombs'],exclusive='empire-aviation',unlocks=['aircraft-guided-bombs','aircraft-arm','aircraft-glide-cluster'])
n('DHNodeEmpireHeavyFighter',E,b,4,1,250,'heavy-fighter','Тяжёлый истребитель F-35','Вершина авиации: в ангаре можно поднимать F-35. Нужны F-5C, доктрина авиации и карманные сканеры.','F-35 heavy fighter','Aviation capstone: the F-35 can be raised from the hangar. Requires the F-5C, an aviation doctrine and pocket scanners.',requires=['DHNodeEmpireFighter','DHNodeEmpireScanners'],requiresAny=['DHNodeEmpireAirAssault','DHNodeEmpireAirPrecision'],equipment=['DHHeavyFighterAircraft'])
b='vehicles'
n('DHNodeEmpireHumvee',E,b,1,0,100,'humvee','Хамви','Лёгкая машина с пулемётом в турели: приходит в трюм лёгкого лифта техники.','Humvee','A light vehicle with a turret machine gun: delivered to the light vehicle lift hold.',unlocks=['humvee'])
n('DHNodeEmpireArmor',E,b,1,1,70,'armor','Бронекомплекты МБ-3Р','Два комплекта модульной брони МБ-3Р.','MB-3R armour kits','Two MB-3R modular armour kits.',unlocks=['armor-mb3r'])
n('DHNodeEmpireTank',E,b,2,0,160,'tank','Обвесы танка','Премиум-модули имперского танка: 30-мм автопушка, огнемёт DRG, ПТУР TOW, гранатомёт, сенсорный блок, форсаж и артиллерийский прицел. Танк в трюме доступен со старта со стоковым орудием, куполом и дымом.','Tank modules','Premium Imperial tank modules: 30 mm autocannon, DRG flamer, TOW, grenade launcher, sensor array, overdrive and artillery sight. The tank itself is available from round start with the stock gun, cupola and smoke.',requires=['DHNodeEmpireHumvee'],hardpoints=['DHHardpointTankEmpireAutocannon','DHHardpointTankEmpireFlamer','DHHardpointTankEmpireTOW','DHHardpointTankEmpireGrenadeLauncher','DHHardpointTankSensorArray','DHHardpointTankOverdrive','DHHardpointTankArtilleryModule'])
n('DHNodeEmpireRiver',E,b,2,1,60,'river','Переправы и укрепления','Понтоны, надувные лодки и складные баррикады.','Crossings and barricades','Pontoons, inflatable boats and folding barricades.',requires=['DHNodeEmpireArmor'],unlocks=['pontoons','boats','folding-barricades'])
n('DHNodeEmpireApcModules',E,b,2,2,100,'apc-modules','Обвесы БТР','Премиум-модули IM-30: вертикальная пусковая VLS и курсовое орудие вместо коаксиального пулемёта.','APC modules','Premium IM-30 modules: the VLS vertical launcher and the bow gun in place of the coaxial machine gun.',requires=['DHNodeEmpireHumvee'],hardpoints=['DHHardpointIM30VLS','DHHardpointIM30BowGun'])
n('DHNodeEmpireHeavyInfantry',E,b,3,0,150,'heavy-infantry','Тяжёлая пехота','Доктрина десанта: «Молотобоец», импланты и протезы.','Heavy infantry','Landing doctrine: the Hammerer kit, implants and prosthetics.',requires=['DHNodeEmpireRiver'],exclusive='empire-landing',unlocks=['armor-molotoboets','implants','prosthetics'])
n('DHNodeEmpireAirmobile',E,b,3,1,150,'airmobile','Аэромобильность','Доктрина десанта: техника на 50% дешевле в пополнении, лифты на 30% быстрее.','Air mobility','Landing doctrine: vehicle restocks cost 50% less, lifts are 30% faster.',requires=['DHNodeEmpireRiver'],exclusive='empire-landing',discount=0.5,discountCategory=CAT+'vehicles',elevatorTime=0.7)
b='recon'
n('DHNodeEmpireScanners',E,b,1,0,60,'scanners','Карманные сканеры','Ящик карманных сканеров для отделений.','Pocket scanners','A crate of pocket scanners for the squads.',unlocks=['pocket-scanners'])
n('DHNodeEmpireCamoField',E,b,2,0,110,'camo-field','Маскировочное поле','Генератор маскировочного поля.','Camouflage field','A camouflage field generator.',requires=['DHNodeEmpireScanners'],unlocks=['camo-generator'])
n('DHNodeEmpireCamo',E,b,3,0,150,'camo','Маскировка','Доктрина разведки: модули маскировки для брони снайперов и разведчиков.','Concealment','Recon doctrine: camouflage modules for snipers\' and scouts\' armour.',requires=['DHNodeEmpireCamoField'],exclusive='empire-recon',unlocks=['camo-modules'])
n('DHNodeEmpireJamming',E,b,3,1,150,'jamming','Глушение','Доктрина разведки: полевые глушилки связи и сканеров.','Jamming','Recon doctrine: field jammers against radios and scanners.',requires=['DHNodeEmpireCamoField'],exclusive='empire-recon',unlocks=['em-jammers'])
# ---------------- Республика ----------------
b='engineering'
n('DHNodeRepublicFolding',R,b,1,0,60,'folding','Складные баррикады','Складные баррикады МБ-6.','Folding barricades','MB-6 folding barricades.',unlocks=['folding-barricades'])
n('DHNodeRepublicDepots',R,b,1,1,80,'depots','Расширенные склады','Склады гарнизона принимают больше: потолок запаса всех позиций снабжения в полтора раза выше.','Expanded depots','The garrison holds more: the stock ceiling of every supply item is half again as high.',maxBonus=0.5)
n('DHNodeRepublicRiver',R,b,2,0,60,'river','Переправы','Понтоны и надувные лодки.','Crossings','Pontoons and inflatable boats.',requires=['DHNodeRepublicFolding'],unlocks=['pontoons','boats'])
n('DHNodeRepublicMaterials',R,b,2,1,100,'materials','Стройматериалы','Пласталь и термоядерное топливо.','Building materials','Plasteel and fusion fuel.',requires=['DHNodeRepublicDepots'],unlocks=['plasteel','fusion-fuel'])
n('DHNodeRepublicEconomy',R,b,2,2,110,'economy','Тыловое хозяйство','Гарнизон бережёт каждую точку: доход очков командования выше на 15%.','Rear services','The garrison makes the most of every point: command point income is 15% higher.',requires=['DHNodeRepublicDepots'],incomeBonus=0.15)
n('DHNodeRepublicDeepDefence',R,b,3,0,150,'deep-defence','Глубокая оборона','Доктрина обороны: склады ещё в полтора раза больше, инженерное снабжение на 50% дешевле.','Defence in depth','Defence doctrine: depots half again as large, engineering restocks 50% cheaper.',requires=['DHNodeRepublicMaterials'],exclusive='republic-defence',maxBonus=0.5,discount=0.5,discountCategory=CAT+'engineering')
n('DHNodeRepublicMobileDefence',R,b,3,1,150,'mobile-defence','Мобильная оборона','Доктрина обороны: лифты вдвое быстрее, техника на 30% дешевле в пополнении.','Mobile defence','Defence doctrine: lifts twice as fast, vehicle restocks 30% cheaper.',requires=['DHNodeRepublicMaterials'],exclusive='republic-defence',elevatorTime=0.5,discount=0.3,discountCategory=CAT+'vehicles')
n('DHNodeRepublicWarEconomy',R,b,4,1,220,'war-economy','Военная экономика','Вершина инженерии: доход очков ещё на 20% выше. Нужна доктрина обороны и тыловое хозяйство.','War economy','Engineering capstone: command point income another 20% higher. Requires a defence doctrine and rear services.',requires=['DHNodeRepublicEconomy'],requiresAny=['DHNodeRepublicDeepDefence','DHNodeRepublicMobileDefence'],incomeBonus=0.2)
b='air-defence'
n('DHNodeRepublicManpads',R,b,1,0,100,'manpads','ПЗРК','Переносные зенитные ракетные комплексы и ракеты к ним.','MANPADS','Man-portable air defence launchers and missiles.',unlocks=['manpads','manpads-missiles'])
n('DHNodeRepublicFlakDepots',R,b,2,0,90,'flak-depots','Зенитные склады','Пополнение раздела «ПВО» на 25% дешевле.','Flak depots','Restocking the air defence section costs 25% less.',requires=['DHNodeRepublicManpads'],discount=0.25,discountCategory=CAT+'air-defence')
n('DHNodeRepublicLayeredAD',R,b,3,0,150,'layered-ad','Эшелонированная ПВО','Доктрина ПВО: зенитное снабжение ещё на 40% дешевле — небо закрыто.','Layered air defence','Air defence doctrine: AA restocks another 40% cheaper — the sky is closed.',requires=['DHNodeRepublicFlakDepots'],exclusive='republic-ad',discount=0.4,discountCategory=CAT+'air-defence')
n('DHNodeRepublicOrbitalShield',R,b,3,1,150,'orbital-shield','Противоорбитальный щит','Доктрина ПВО: снаряды ПКО на 40% дешевле в пополнении.','Orbital shield','Air defence doctrine: anti-orbital shells 40% cheaper to restock.',requires=['DHNodeRepublicFlakDepots'],exclusive='republic-ad',discount=0.4,discountCategory=CAT+'anti-orbital')
n('DHNodeRepublicHeavyShells',R,b,4,1,240,'heavy-ao-shells','Тяжёлые снаряды ПКО','Вершина ПВО: 700-мм снаряды противоорбитальных орудий. Нужна доктрина ПВО и стройматериалы.','Heavy anti-orbital shells','Air defence capstone: 700 mm shells for the anti-orbital guns. Requires an air defence doctrine and building materials.',requires=['DHNodeRepublicMaterials'],requiresAny=['DHNodeRepublicLayeredAD','DHNodeRepublicOrbitalShield'],unlocks=['shells-700'])
b='fire'
n('DHNodeRepublicMortarSpecial',R,b,1,0,60,'mortar-special','Специальные мины','Дымовые, осветительные и зажигательные мины для миномётов.','Special mortar rounds','Smoke, illumination and incendiary rounds for the mortars.',unlocks=['mortar-special'])
n('DHNodeRepublicATGM',R,b,1,1,120,'atgm','ПТУР','Противотанковый ракетный комплекс с управлением по проводу и ракеты к нему.','ATGM','A wire-guided anti-tank missile launcher and missiles for it.',unlocks=['atgm','atgm-missiles'])
n('DHNodeRepublicFieldGuns',R,b,2,0,110,'field-guns','Пехотные пушки','90-мм пехотные пушки и снаряды к ним.','Infantry guns','90 mm infantry guns and their shells.',requires=['DHNodeRepublicMortarSpecial'],unlocks=['field-gun-90'])
n('DHNodeRepublicBarrage',R,b,3,0,150,'barrage','Огневой вал','Доктрина огня: пополнение раздела «Артиллерия» на 40% дешевле.','Rolling barrage','Fire doctrine: restocking the artillery section costs 40% less.',requires=['DHNodeRepublicFieldGuns'],exclusive='republic-fire',discount=0.4,discountCategory=CAT+'artillery')
n('DHNodeRepublicAntiTank',R,b,3,1,150,'anti-tank','Противотанковая оборона','Доктрина огня: спецснаряды 90-мм пушек — кумулятивные, картечь, дымовые, осветительные.','Anti-tank defence','Fire doctrine: special 90 mm rounds — HEAT, canister, smoke, illumination.',requires=['DHNodeRepublicFieldGuns'],exclusive='republic-fire',unlocks=['field-gun-90-special'])
b='vehicles'
n('DHNodeRepublicHumvee',R,b,1,0,100,'humvee','Хамви','Лёгкая машина с пулемётом в турели: приходит в трюм лёгкого лифта техники.','Humvee','A light vehicle with a turret machine gun: delivered to the light vehicle lift hold.',unlocks=['humvee'])
n('DHNodeRepublicArmor',R,b,1,1,70,'armor','Бронекомплекты МБ-3Р','Два комплекта модульной брони МБ-3Р.','MB-3R armour kits','Two MB-3R modular armour kits.',unlocks=['armor-mb3r'])
n('DHNodeRepublicTank',R,b,2,0,160,'tank','Обвесы танка','Премиум-модули танков Республики: рельсотрон, ПТУР HJ-35, сенсорный блок, форсаж и артиллерийский прицел. Танк в трюме доступен со старта со стоковым орудием, коаксом и дымом.','Tank modules','Premium Republic tank modules: railgun, HJ-35 ATGM, sensor array, overdrive and artillery sight. The tank itself is available from round start with the stock gun, coax and smoke.',requires=['DHNodeRepublicHumvee'],hardpoints=['DHHardpointTankRepublicRailgun','DHHardpointTankRepublicHJ35','DHHardpointTankSensorArray','DHHardpointTankOverdrive','DHHardpointTankArtilleryModule'])
n('DHNodeRepublicMedicine',R,b,2,1,80,'medicine','Протезирование','Протезы для раненых.','Prosthetics','Prosthetics for the wounded.',requires=['DHNodeRepublicArmor'],unlocks=['prosthetics'])
n('DHNodeRepublicApcModules',R,b,2,2,100,'apc-modules','Обвесы БТР','Премиум-модули RAM-45: миниган и курсовой ПТУР HJ-35 вместо штатных орудий.','APC modules','Premium RAM-45 modules: the rotary machine gun and the hull HJ-35 launcher in place of the stock guns.',requires=['DHNodeRepublicHumvee'],hardpoints=['DHHardpointRAM45Minigun','DHHardpointRAM45HJ35'])
n('DHNodeRepublicHeavyInfantry',R,b,3,0,150,'heavy-infantry','Тяжёлая пехота','Доктрина гарнизона: «Молотобоец» и импланты.','Heavy infantry','Garrison doctrine: the Hammerer kit and implants.',requires=['DHNodeRepublicMedicine'],exclusive='republic-garrison',unlocks=['armor-molotoboets','implants'])
n('DHNodeRepublicFieldHospital',R,b,3,1,150,'field-hospital','Полевой госпиталь','Доктрина гарнизона: медицинское снабжение на 50% дешевле, доход очков на 10% выше.','Field hospital','Garrison doctrine: medical restocks 50% cheaper, command point income 10% higher.',requires=['DHNodeRepublicMedicine'],exclusive='republic-garrison',discount=0.5,discountCategory=CAT+'medical',incomeBonus=0.1)
b='recon'
n('DHNodeRepublicScanners',R,b,1,0,60,'scanners','Карманные сканеры','Ящик карманных сканеров для отделений.','Pocket scanners','A crate of pocket scanners for the squads.',unlocks=['pocket-scanners'])
n('DHNodeRepublicCamoField',R,b,2,0,110,'camo-field','Маскировочное поле','Генератор маскировочного поля.','Camouflage field','A camouflage field generator.',requires=['DHNodeRepublicScanners'],unlocks=['camo-generator'])
n('DHNodeRepublicCamo',R,b,3,0,150,'camo','Маскировка','Доктрина разведки: модули маскировки для брони снайперов и разведчиков.','Concealment','Recon doctrine: camouflage modules for snipers\' and scouts\' armour.',requires=['DHNodeRepublicCamoField'],exclusive='republic-recon',unlocks=['camo-modules'])
n('DHNodeRepublicJamming',R,b,3,1,150,'jamming','Глушение','Доктрина разведки: полевые глушилки связи и сканеров.','Jamming','Recon doctrine: field jammers against radios and scanners.',requires=['DHNodeRepublicCamoField'],exclusive='republic-recon',unlocks=['em-jammers'])

BR={'logistics':('Логистика','Logistics'),'fire':('Огневая поддержка','Fire support'),'aviation':('Авиация','Aviation'),
    'vehicles':('Десант и техника','Landing force and vehicles'),'recon':('Разведка и РЭБ','Recon and EW'),
    'engineering':('Инженерия','Engineering'),'air-defence':('ПВО и ПКО','Air and orbital defence')}
ids={x['id'] for x in N}
for x in N:
    for k in ('requires','requiresAny'):
        for r in x['f'].get(k,[]): assert r in ids, r
order={'Empire':['logistics','fire','aviation','vehicles','recon'],'Republic':['engineering','air-defence','fire','vehicles','recon']}
def key(x):
    pre='empire' if x['fac']==E else 'republic'
    return f"dh-command-node-{pre}-{x['key']}"
out=[]
for fac,title in [(E,'Империя'),(R,'Республика')]:
    out.append(f'# --- {title} ---\n')
    for br in order[fac]:
        out.append(f'# {BR[br][0]}\n')
        for x in [x for x in N if x['fac']==fac and x['br']==br]:
            L=['- type: dhSupplyNode',f"  id: {x['id']}",f"  faction: {fac}",f"  branch: dh-command-branch-{br}",f"  name: {key(x)}",f"  description: {key(x)}-desc",f"  tier: {x['tier']}"]
            if x['slot']: L.append(f"  slot: {x['slot']}")
            L.append(f"  cost: {x['cost']}")
            f=x['f']
            for k in ('requires','requiresAny','unlocks','equipment','hardpoints'):
                if f.get(k): L.append(f"  {k}: [ {', '.join(f[k])} ]")
            for k in ('exclusive','discountCategory'):
                if f.get(k): L.append(f"  {k}: {f[k]}")
            for k in ('incomeBonus','maxBonus','elevatorTime','discount'):
                if k in f: L.append(f"  {k}: {f[k]}")
            out.append('\n'.join(L)+'\n\n')
nodes=''.join(out)
p='Resources/Prototypes/_DarkestHour/Supply/command_tree.yml'
s=open(p).read()
i=s.index('# --- Империя ---'); j=s.index('# --- Компьютеры штаба ---')
head='''# DarkestHour: древо командования «Осады» (план осады п. 3, решения автора 2026-11-19, 2026-12-03). Узлы открывает
# командование за очки командования на компьютере штаба (DHComputerCommandTree*). У стороны 4–5 веток по ступеням:
# 1–2 — базовые узлы, 3 — доктрина (exclusive: из пары открывается один), 4 — вершина (requires из другой ветки и
# requiresAny — любая доктрина ветки). Узел даёт позиции каталога (unlocks), машины (equipment: самолёты авиалифта,
# поддоны техники в трюме), обвесы техники (hardpoints), пассивные бонусы (incomeBonus, maxBonus, elevatorTime,
# discount). Со старта открыто только базовое снабжение: всё, что указано в unlocks/equipment/hardpoints, закрыто до
# узла. Танк со старта; премиум-обвесы — через узлы ветки техники. Сгенерировано: Tools/_DarkestHour/supply/gen_tree.py.
# Код — DHCommandPointsSystem.

'''
s=head+nodes+s[j:]
open(p,'w').write(s)
# locale
ru=['# Сгенерировано Tools/_DarkestHour/supply/gen_tree.py — правьте там.','','## Древо командования: ветки и узлы (решение автора 2026-12-03)']
en=['# Generated by Tools/_DarkestHour/supply/gen_tree.py — edit it there.','','## Command tree: branches and nodes (2026-12-03)']
for br,(r,e) in BR.items():
    ru.append(f'dh-command-branch-{br} = {r}'); en.append(f'dh-command-branch-{br} = {e}')
for x in N:
    ru.append(f"{key(x)} = {x['ru']}"); ru.append(f"{key(x)}-desc = {x['rud']}")
    en.append(f"{key(x)} = {x['en']}"); en.append(f"{key(x)}-desc = {x['end']}")
open('Resources/Locale/ru-RU/_DarkestHour/command_tree.ftl','w').write('\n'.join(ru)+'\n')
open('Resources/Locale/en-US/_DarkestHour/command_tree.ftl','w').write('\n'.join(en)+'\n')
tot={}
for x in N: tot.setdefault(x['fac'],0); tot[x['fac']]+=x['cost']
print(tot, len(N))
