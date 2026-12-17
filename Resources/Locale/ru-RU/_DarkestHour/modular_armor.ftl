## DarkestHour: модульная броня

dh-armor-module-wrong-faction = Этот модуль не подходит к этому костюму.
dh-armor-module-slot-taken = Это гнездо уже занято.
dh-armor-module-installed = { CAPITALIZE($module) } встаёт на место.
dh-armor-module-broken = { CAPITALIZE($module) } разлетается на куски!
dh-armor-module-repaired = Вы завариваете треснувшие пластины.
dh-armor-verb-remove = Снять: { $module }

dh-armor-examine-module = { CAPITALIZE($module) }: { $percent }%
dh-armor-examine-special = Особая система: { $module }
dh-armor-examine-empty = Модулей брони нет.
dh-armor-module-examine-class = Класс защиты: { $level } ({ $class }).
dh-armor-part-examine-class = Класс защиты: { $level }.
dh-armor-module-examine-integrity = Целостность: { $percent }%.
dh-armor-module-examine-broken = [color=red]Сломан[/color] — заварите, чтобы починить.
dh-armor-class-light = лёгкий
dh-armor-class-heavy = тяжёлый
dh-armor-class-composite = композитный
dh-armor-class-experimental = экспериментальный
dh-armor-class-recon = разведывательный
dh-armor-class-pilot = пилотский

dh-armor-automed-status = Автомедик взведён и следит за вашим состоянием.
dh-armor-automed-injected = Броня вводит вам омниреазин.

dh-armor-automed-examine-volume = Лекарство: [color=#7fd4ff]{ $volume }/{ $max } ед.[/color] — осталось { $doses } { $doses ->
    [one] доза
    [few] дозы
   *[other] доз
}.
dh-armor-automed-examine-reagent = — { $reagent }: { $amount } ед.
dh-armor-automed-examine-ready = [color=#5fd35f]Готов[/color]: вводит, когда урон носителя достигает { $threshold }.
dh-armor-automed-examine-cooldown = [color=yellow]Перезарядка[/color]: { $seconds } с.
dh-armor-automed-examine-empty = [color=red]Пуст[/color] — заправьте шприцем.
dh-armor-storage-examine = Вмещает { $count } { $count ->
    [one] предмет
    [few] предмета
   *[other] предметов
}. Открывается действием особой системы.
dh-armor-weapon-examine-stowed = Встроенное оружие ({ $weapon }): убрано.
dh-armor-weapon-examine-out = Встроенное оружие ({ $weapon }): [color=yellow]выдвинуто[/color].

## Класс брони / бронепробития (значок при осмотре)
dh-armor-verb-text = Класс брони
dh-armor-verb-class = Класс брони: [color=cyan]{ $level }[/color].
dh-armor-verb-class-parts = Класс [color=cyan]{ $level }[/color]: { $parts }.
dh-armor-verb-parts = Защищает: { $parts }.
dh-armor-verb-suit = Модули корпуса:

## Комментарии к броне в стиле CMU (flavor / техзаметки)
dh-armor-comment-generic = Полевая пометка: керамика на арамиде. Держит осколки и мягкий нос; бронебойный сердечник винтовки всё ещё кусает.
dh-armor-comment-light = Техзаметка: лёгкая керамика — ставка на подвижность. Хорошо против пистолета и осколков; бронебой на дистанции прошивает.
dh-armor-comment-heavy = Техзаметка: тяжёлый пакет пластин. Держит винтовочный БП на боевой дистанции; масса грузит носителя и режет спринт.
dh-armor-comment-composite = Техзаметка: композитный сэндвич — базовый 4-й класс (лёгкий модуль). Дёшево менять в поле, тонкий против выделенного БП.
dh-armor-comment-experimental = Техзаметка: экспериментальный ламинат. Класс 5 (обычный модуль) со странным нагревом; держите сварку под рукой.
dh-armor-comment-recon = Техзаметка: разведфаска — тонкая, тихая, дружелюбна к датчикам. Не бункерный костюм.
dh-armor-comment-pilot = Техзаметка: пилотская вставка — в первую очередь осколки и огонь кабины; не для долгого окопа.
dh-armor-comment-part = Штамп выдачи: прикрытие класса [color=cyan]{ $level }[/color]. После близкого ОФ проверьте швы.
dh-armor-comment-suit = Заметка по носителю: баллистику держат пластины; каркас — герметичность, питание и крепления. Осмотрите модули до высадки.
dh-armor-comment-exo-light = Заметка по экзо: лёгкая рама — без спецсистемы, лёгкий прирост скорости, только композитные пластины.
dh-armor-comment-exo-medium = Заметка по экзо: средний герметичный каркас. Несёт пластины МБ-4 / МБ-4Л без нетто-веса пластин; спецсистема на силовом блоке.
dh-armor-comment-exo-heavy = Заметка по экзо: тяжёлая рама. Берёт тяжёлые пластины, сильнее бьёт в рукопашной, медленнее спринт под полной нагрузкой.
dh-armor-verb-module = { $slot }: класс [color=cyan]{ $level }[/color] ({ $class }), целостность { $percent }%.
dh-armor-verb-module-broken = { $slot }: [color=red]сломан[/color] — не защищает.
dh-armor-verb-slot-empty = { $slot }: [color=gray]пусто[/color] — не защищено.
dh-armor-slot-torso = Торс
dh-armor-slot-armleft = Левая рука
dh-armor-slot-armright = Правая рука
dh-armor-slot-legleft = Левая нога
dh-armor-slot-legright = Правая нога
dh-armor-slot-special = Спецсистема
dh-armor-slot-special2 = Вторая спецсистема
dh-armor-part-head = голова
dh-armor-part-torso = торс
dh-armor-part-armleft = левая рука
dh-armor-part-armright = правая рука
dh-armor-part-handleft = левая кисть
dh-armor-part-handright = правая кисть
dh-armor-part-legleft = левая нога
dh-armor-part-legright = правая нога
dh-armor-part-footleft = левая стопа
dh-armor-part-footright = правая стопа
dh-penetration-verb-text = Бронепробитие
dh-penetration-verb-class = Класс бронепробития: [color=orange]{ $level }[/color].
dh-penetration-verb-hint = Пробивает броню классов 0–{ $level }; более прочная броня держит (заброневой удар).

## Пластины жилетов (классы 1–3; без пластины — 0 защиты)
dh-vest-plate-slot-taken = В этом жилете уже стоит пластина.
dh-vest-plate-wrong-class = Этому жилету нужна пластина класса { $need } (эта — класса { $have }).
dh-vest-plate-broken = Пластина разбита — заварите или замените.
dh-vest-plate-installed = { CAPITALIZE($plate) } садится в носитель.
dh-vest-plate-removed = Вы вынимаете { $plate } из носителя.
dh-vest-plate-verb-remove = Снять { $plate }
dh-vest-plate-verb-remove-short = Снять пластину
dh-vest-plate-examine = Пластина на месте: класс [color=cyan]{ $level }[/color] (носитель { $required }), прочность { $percent }%.
dh-vest-plate-examine-empty = [color=red]Нет пластины[/color] — нужен класс { $required }; жилет не даёт баллистической защиты.
dh-armor-plate-examine-class = Класс пластины жилета: { $level }.
dh-armor-plate-examine-integrity = Прочность: { $percent }%.
dh-armor-plate-examine-broken = [color=red]Разбита[/color] — нет защиты, пока не почините или не замените.
dh-armor-plate-broken = { CAPITALIZE($plate) } раскалывается!

## Застрявшие пули (этап ремонта до сварки; тот же предмет, что при хирургии)
dh-armor-stuck-bullets-examine = [color=orange]Застряло пуль: { $count }[/color] — сначала извлеките гемостатом, потом варите.
dh-armor-stuck-bullets-block-repair = Металл в пластине мешает сварке ({ $count }). Сначала извлеките пули.
dh-armor-stuck-bullets-extracted = Вы извлекаете { $count } { $count ->
    [one] деформированную пулю
    [few] деформированные пули
   *[other] деформированных пуль
}.
dh-armor-status-integrity = Прочность: [color=cyan]{ $percent }%[/color]
dh-armor-status-broken = [color=red]Разбита[/color]
dh-armor-status-stuck = [color=orange]Застряло: { $count }[/color]

ent-DHExtractedBullet = извлечённая пуля
ent-DHExtractedBullet-desc = Деформированная пуля из бронепластины или тела. Гнутая, в крови, как патрон уже не годится.

# Экзоскелеты (DHExoskeletonComponent)
dh-exo-speed-same = без изменений
dh-exo-class-light = лёгкий
dh-exo-class-medium = средний
dh-exo-class-heavy = тяжёлый
dh-exo-no-special = На этот экзоскелет спецсистему не поставить.
dh-exo-wrong-plate = { CAPITALIZE($exo) } экзоскелет не принимает такие пластины (класс «{ $plate }»).
dh-exo-examine = [color=lightblue]{ CAPITALIZE($exo) } экзоскелет[/color]: пластины классов { $plates }; скорость { $speed }, берёт на себя { $load }% веса снаряжения, удар в ближнем бою (кулаком и оружием) +{ $melee }% и ещё +{ $blunt } дробящего.

## Ком-модуль и приказы (план осады п. 26)
dh-armor-comms-status = Ком-модуль на связи. Приказы — кнопками «Держать позицию», «В атаку», «Двигаться».
dh-order-issued = { CAPITALIZE($user) }: «{ $order }»
dh-order-shout-hold = Держать позицию!
dh-order-shout-attack = В атаку!
dh-order-shout-move = Двигаемся, бегом!
dh-order-received-hold = Приказ: держать позицию — вы стойче держите удар.
dh-order-received-attack = Приказ: в атаку — вы точнее стреляете.
dh-order-received-move = Приказ: двигаться — вы бежите быстрее.

## Молоты и кувалды (план осады п. 25)
dh-charge-strike = Удар с разбега!
dh-can-opening = Вы вскрываете банку ножом…

# Пехотный щит ЭМБ-5
dh-infantry-shield-down = Щит упал!
dh-infantry-shield-up = Щит снова поднят.
dh-infantry-shield-burned = Излучатель щита сгорел!
dh-infantry-shield-examine = Пехотный щит: [color=#7fdcff]{ $charges }/{ $max }[/color] попаданий, излучатель — { $integrity }%.
dh-infantry-shield-examine-burned = Излучатель пехотного щита [color=red]сгорел[/color].

# Жизнеобеспечение МБ-4КП
dh-armor-lifesupport-on = Жизнеобеспечение включено: воздух и обогрев из системы.
dh-armor-lifesupport-off = Жизнеобеспечение выключено.
dh-armor-lifesupport-empty = Запас жизнеобеспечения исчерпан — нужен баллон.
dh-armor-lifesupport-depleted = Жизнеобеспечение выдохлось! Подключите баллон.
dh-armor-lifesupport-examine-on = Жизнеобеспечение [color=#5fd35f]включено[/color]: запас { $minutes } мин { $seconds } с ({ $percent }%).
dh-armor-lifesupport-examine-off = Жизнеобеспечение выключено: запас { $minutes } мин { $seconds } с ({ $percent }%), восполняется.
dh-infantry-shield-status = Пехотный щит работает сам: держит пули, пока заряжен. Осмотрите броню, чтобы увидеть заряды.

dh-armor-camo-on = Маскировка включена: вы скрыты от приборов. Не бегите.
dh-armor-camo-off = Маскировка выключена.
dh-armor-camo-empty = Запас маскировки исчерпан — дайте модулю восстановиться.
dh-armor-camo-depleted = Запас маскировки кончился — вас видно!
dh-armor-camo-broken-run = Вы побежали — маскировка сорвана!
dh-armor-camo-examine-on = Маскировка [color=#5fd35f]включена[/color]: запас { $minutes } мин { $seconds } с ({ $percent }%).
dh-armor-camo-examine-off = Маскировка выключена, запас { $minutes } мин { $seconds } с ({ $percent }%).
