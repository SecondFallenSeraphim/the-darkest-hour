# Штурмовик (DHAircraftSystem)
dh-aircraft-examine = Топливо: [color=yellow]{ $fuel }/{ $max }[/color]. Прочность: [color=yellow]{ $integrity }/{ $maxIntegrity }[/color]. ЛТЦ: [color=yellow]{ $flares }/{ $maxFlares }[/color].
dh-aircraft-flares-full = ЛТЦ уже полные.
dh-aircraft-flares-loaded = ЛТЦ заряжены: { $flares }.
dh-aircraft-repair-full = Самолёт цел.
dh-aircraft-repaired = Залатано. Прочность: { $integrity }.
dh-aircraft-verb-refuel = Заправить из бака рядом
dh-aircraft-refuel-full = Баки полные.
dh-aircraft-refueled = Залито { $amount } ед. топлива.
dh-aircraft-refuel-no-tank = Рядом нет бака с горючим — подкатите его к самолёту.
dh-aircraft-cannot-unbuckle = В воздухе из кресла не выйти — только катапультироваться.

dh-aircraft-lift-examine-lowered = Лифт опущен: самолёт в ангаре под палубой.
dh-aircraft-lift-examine-raising = Лифт поднимается.
dh-aircraft-lift-examine-raised = Лифт поднят.
dh-aircraft-lift-examine-lowering = Лифт опускается.
dh-aircraft-lift-verb-raise = Поднять самолёт
dh-aircraft-lift-verb-lower = Опустить самолёт в ангар
dh-aircraft-lift-empty = В ангаре нет самолёта.
dh-aircraft-lift-not-stowed = Самолёт не в ангаре: он на палубе или в воздухе.
dh-aircraft-lift-not-parked = Самолёт должен стоять на лифте.
dh-aircraft-lift-occupied = В кабине пилот — пусть сначала выйдет.

dh-aircraft-control-on = Ручка управления: WASD задаёт курс.
dh-aircraft-control-off = Ручка управления отпущена.
dh-aircraft-hooked = Сцеплено с катапультой.
dh-aircraft-unhooked = Отцеплено от катапульты.
dh-aircraft-blocker-lift = Самолёт должен стоять на поднятом лифте у катапульты.
dh-aircraft-blocker-state = Самолёт не на палубе.
dh-aircraft-blocker-hook = Сначала подцепитесь к катапульте.
dh-aircraft-blocker-fuel = Мало топлива для взлёта.
dh-aircraft-blocker-damage = Самолёт повреждён — нужен ремонт сваркой.
dh-aircraft-blocker-orbit = Авианосец не в атмосфере — взлетать некуда.
dh-aircraft-blocker-no-space = Эта машина в космос не ходит.
dh-aircraft-no-carrier = Авианосца нет в этом небе — садиться некуда.
dh-aircraft-returning = Автопилот: заход на посадку.
dh-aircraft-return-cancelled = Автопилот отключён.
dh-aircraft-flares-ground = ЛТЦ — только в воздухе.
dh-aircraft-flares-empty = ЛТЦ кончились!
dh-aircraft-flares-fired = ЛТЦ отстреляны. Осталось: { $left }.
dh-aircraft-airborne = Отрыв! Вы в атмосфере. WASD — курс.
dh-aircraft-spaceborne = Отрыв! Вы в космосе. Оружие выключено. WASD — курс.
dh-aircraft-climbed = Набор завершён — вакуум. Оружие молчит; ПВО и ПКО до вас не достают.
dh-aircraft-descended = Спуск завершён — атмосфера. Оружие снова работает.
dh-aircraft-climb-failed = Набор не удался.
dh-aircraft-descend-failed = Спуск не удался.
dh-aircraft-climb-blocker-state = Набор — только из атмосферного полёта.
dh-aircraft-climb-blocker-fuel = Мало топлива для набора.
dh-aircraft-climb-blocker-atmosphere = Набор начинается только из слоя атмосферы.
dh-aircraft-descend-blocker-state = Спуск — только из космоса.
dh-aircraft-descend-blocker-fuel = Мало топлива для спуска.
dh-aircraft-descend-blocker-body = Нет тела в досягаемости — подойдите ближе к планете.
dh-aircraft-fire-space-disabled = В космосе оружие выключено.
dh-aircraft-no-fuel = Топливо кончилось!
dh-aircraft-low-fuel = Мало топлива — пора на посадку.
dh-aircraft-touchdown = Касание. Пробег к лифту.
dh-aircraft-parked = Самолёт на лифте.
dh-aircraft-aa-lock = ПВО захватило цель! Отстрелите ЛТЦ!
dh-aircraft-hit = Попадание! Прочность: { $integrity }.
dh-aircraft-ejected = Вы катапультировались!
dh-aircraft-crashed = Самолёт разбился!

dh-aircraft-ui-status = Состояние: { $state }
dh-aircraft-state-stowed = в ангаре
dh-aircraft-state-parked = на палубе
dh-aircraft-state-launching = разгон катапультой
dh-aircraft-state-airborne = в атмосфере
dh-aircraft-state-returning = автопилот, заход на посадку
dh-aircraft-state-landing = пробег после посадки
dh-aircraft-state-space = в космосе
dh-aircraft-ui-fuel = Топливо: { $fuel }/{ $max } (для взлёта — { $takeoff })
dh-aircraft-ui-integrity = Прочность: { $integrity }/{ $max }
dh-aircraft-ui-flares = ЛТЦ: { $flares }/{ $max }
dh-aircraft-ui-flares-active = ЛТЦ: { $flares }/{ $max } — завеса активна
dh-aircraft-ui-position = Над полем боя: X { $x }, Y { $y }, курс { $heading }°
dh-aircraft-ui-position-space = В космосе: X { $x }, Y { $y }, курс { $heading }° — оружие выключено
dh-aircraft-ui-position-deck = На палубе авианосца
dh-aircraft-ui-speed = Скорость: { $speed }%
dh-aircraft-ui-hook = Подцепиться к катапульте
dh-aircraft-ui-unhook = Отцепиться
dh-aircraft-ui-launch = Взлёт
dh-aircraft-ui-return = Посадка (автопилот)
dh-aircraft-ui-return-cancel = Отменить заход
dh-aircraft-ui-control-on = Взять ручку (WASD)
dh-aircraft-ui-control-off = Отпустить ручку
dh-aircraft-ui-climb = Набор в космос
dh-aircraft-ui-descend = Спуск в атмосферу
dh-aircraft-ui-space-hint = Космос: оружие выключено. ПВО и ПКО до вас не достают. Спуститесь, чтобы бить.

dh-job-carrier-attack-pilot-name = Пилот атмосферной авиации
dh-job-carrier-attack-pilot-desc = Летайте на штурмовике, истребителе или тяжёлом истребителе: выберите машину на компьютере лифта, поднимите её, проследите за заправкой и ЛТЦ, взлетайте с катапульты и поддерживайте десант с воздуха. Над зенитками отстреливайте ЛТЦ. Тяжёлый истребитель также взлетает в космос, набирает из атмосферы и спускается обратно.

# Бреющий заход (этап 2)
dh-aircraft-state-pass = бреющий заход
dh-aircraft-cannon-full = Пушечные контейнеры полные.
dh-aircraft-cannon-loaded = Контейнер на узле { $slot } заряжен: { $rounds } снарядов.
dh-aircraft-hardpoints-full = Все узлы подвески заняты.
dh-aircraft-load-not-parked = Заряжать можно только самолёт на палубе (сначала поднимите его из ангара лифтом).
dh-aircraft-munition-loaded = Подвешено на узел { $slot }.
dh-aircraft-pass-blocker-state = Заход — только из атмосферы.
dh-aircraft-pass-blocker-route = Задайте линию захода: правый клик по карте — начало, ещё раз — конец.
dh-aircraft-pass-blocker-fuel = Мало топлива для захода.
dh-aircraft-pass-blocker-surface = Под вами нет поля боя.
dh-aircraft-pass-too-short = Заход слишком короткий (меньше { $min } м).
dh-aircraft-pass-started = Снижение! Бреющий заход.
dh-aircraft-pass-complete = Заход окончен, набор высоты.
dh-aircraft-no-sky = Некуда набирать высоту!
dh-aircraft-altitude-low = Высота бреющего: низко (+2). Точнее, но ПВО опаснее.
dh-aircraft-altitude-medium = Высота бреющего: средне (+3).
dh-aircraft-altitude-high = Высота бреющего: высоко (+4). ПВО слабее, но бомбы и пушка рассеиваются.
dh-aircraft-cannon-empty = Снаряды пушки кончились!
dh-aircraft-cannon-on = Пушка 30 мм взведена: на бреющем бьёт по курсу.
dh-aircraft-cannon-off = Пушка на предохранителе.
dh-aircraft-drop-not-pass = Бомбы сбрасываются только на бреющем.
dh-aircraft-ui-weapons = Пушка 30 мм ({ $pods } конт.): { $ammo }/{ $maxAmmo }. Подвески ({ $loaded }/4): { $pylons }
dh-aircraft-munition-none = [—]
dh-aircraft-munition-bombhe = [ФАБ]
dh-aircraft-ui-altitude = Высота бреющего: { $altitude }
dh-aircraft-altitude-name-low = низко (+2)
dh-aircraft-altitude-name-medium = средне (+3)
dh-aircraft-altitude-name-high = высоко (+4)
dh-aircraft-ui-start-pass = Заход на бреющем
dh-aircraft-ui-clear-pass = Сбросить линию
dh-aircraft-ui-cannon-off = Пушку на предохранитель
dh-aircraft-ui-pass-hint-start = Правый клик по карте — начало захода.
dh-aircraft-ui-pass-hint-end = Правый клик по карте — конец захода.
dh-aircraft-ui-pass-ready = Линия захода задана (правый клик — заново).
dh-aircraft-ui-map-ops-hint = Карта операции: живая поверхность, мачты, покрытие авианосца. Военная база (решётка 3×3 отключена).
dh-aircraft-ui-map-terrain-hint = Местность текущего сектора: заход, цели, баллистика (правый клик).

# Удары из атмосферы и бомбы (этап 3)
dh-aircraft-munition-bombcluster = [КАБ]
dh-aircraft-munition-bombnapalm = [НАП]
dh-aircraft-munition-bombmagnesium = [МАГ]
dh-aircraft-munition-guidedbomb = [УАБ]
dh-aircraft-munition-missileat = [ПТУР]
dh-aircraft-munition-missilehe = [ОФР]
dh-aircraft-ui-target = Цель: { $target }
dh-aircraft-ui-target-none = Цель не выбрана.
dh-aircraft-ui-target-hint = Правый клик по карте — цель для управляемых: метка ЛЦУ, сигнатура РЛС (треугольник) или просто координаты.
dh-aircraft-signature-armor = бронетехника
dh-aircraft-signature-truck = грузовик
dh-aircraft-signature-infantry = пехота
dh-aircraft-target-mark = метка ЛЦУ { $code }
dh-aircraft-target-signature = сигнатура: { $kind }
dh-aircraft-target-coordinates = координаты X { $x }, Y { $y }
dh-aircraft-fire-empty = Не выбрано ни одной заряженной подвески.
dh-aircraft-fire-atmosphere-only = Управляемые боеприпасы пускаются из атмосферы.
dh-aircraft-fire-no-target = Цель не выбрана.
dh-aircraft-fire-out-of-range = Цель дальше { $range } м.
dh-aircraft-fire-needs-lock = Ракете нужна сигнатура техники или метка ЛЦУ.
dh-aircraft-fire-infantry-needs-mark = По пехоте ракету навести только по метке с земли.
dh-aircraft-fire-intercepted = Боеприпас перехвачен ПВО!

# подвесные пушки и спецотсеки
dh-aircraft-munition-cannonpod = [30 мм]
dh-aircraft-munition-droptank = [ПТБ]
dh-aircraft-cannon-no-pod = На узлах нет пушечного контейнера 30 мм.
dh-aircraft-munition-unloaded = Снято с узла { $slot }.
dh-aircraft-verb-unload = Снять с узла { $slot }: { $munition }
dh-aircraft-verb-remove-module = Снять из отсека { $bay }: { $module }
dh-aircraft-module-radar = РЛС
dh-aircraft-module-flaredispenser = блок ЛТЦ
dh-aircraft-module-none = нет
dh-aircraft-module-already = Такой модуль уже стоит.
dh-aircraft-modules-full = Оба спецотсека заняты.
dh-aircraft-module-installed = В отсек { $bay } установлен модуль: { $module }.
dh-aircraft-module-removed = Модуль снят из отсека { $bay }.
dh-aircraft-flares-no-module = Нет блока ЛТЦ!
dh-aircraft-ui-flares-none = ЛТЦ: блок не установлен
dh-aircraft-ui-modules = Спецотсеки: { $modules }

# ПЗРК
dh-manpads-examine-loaded = В трубе [color=yellow]ракета[/color].
dh-manpads-examine-empty = Труба [color=red]пуста[/color] — нужна ракета.
dh-manpads-not-wielded = Возьмите ПЗРК в обе руки.
dh-manpads-empty = Нет ракеты.
dh-manpads-no-target = Цели нет: штурмовик достать можно только на бреющем, в пределах дальности.
dh-manpads-locking = Захват цели...
dh-manpads-lost = Цель потеряна.
dh-manpads-launched = Пуск!
dh-manpads-already-loaded = Ракета уже в трубе.
dh-manpads-reloaded = ПЗРК заряжен.
dh-aircraft-manpads-decoyed = ЛТЦ увели ракету ПЗРК!
dh-aircraft-manpads-missed = Ракета ПЗРК прошла мимо!

dh-aircraft-air-map = Воздух над полем боя (+{ $level })

# Управление вооружением (решение автора 2026-11-13)
dh-aircraft-ui-fire-flares = Отстрелить ЛТЦ
dh-aircraft-ui-open-weapons = Вооружение
dh-aircraft-weapons-title = { $name }: вооружение
dh-aircraft-weapons-hardpoints = Подвески (сколько угодно)
dh-aircraft-weapons-target = Цель
dh-aircraft-weapons-fire = Огонь
dh-aircraft-weapons-computer = Баллистический вычислитель
dh-aircraft-weapons-follow = Карта следит за самолётом
dh-aircraft-weapons-select-all = Выбрать всё
dh-aircraft-weapons-select-none = Снять выбор
dh-aircraft-weapons-clear-target = Сбросить цель
dh-aircraft-weapons-fire-button = ОГОНЬ
dh-aircraft-weapons-pylon = { $slot } · { $munition }
dh-aircraft-weapons-pylon-pod = { $slot } · пушечный контейнер 30 мм — { $rounds } сн.
dh-aircraft-weapons-pylon-tank = { $slot } · ПТБ — { $fuel } ед. топлива
dh-aircraft-weapons-hint-select = Выберите подвески для огня.
dh-aircraft-munition-name-none = пусто
dh-aircraft-munition-name-bombhe = фугасная бомба
dh-aircraft-munition-name-bombcluster = кассетная бомба
dh-aircraft-munition-name-bombnapalm = напалм
dh-aircraft-munition-name-bombmagnesium = магниевая бомба
dh-aircraft-munition-name-guidedbomb = управляемая бомба
dh-aircraft-munition-name-missileat = ПТУР
dh-aircraft-munition-name-missilehe = ракета ОФ
dh-aircraft-munition-name-cannonpod = пушечный контейнер 30 мм
dh-aircraft-munition-name-droptank = подвесной топливный бак
dh-aircraft-computer-nothing = Ничего не выбрано.
dh-aircraft-computer-bombs = Бомбы: { $count }. Падение { $fall } с, упреждение { $lead } кл., рассеивание ±{ $scatter }, шаг серии { $step }.
dh-aircraft-computer-bombs-plan = Не на бреющем: показано, куда лягут при сбросе в начале линии захода; бледная полоса — вдоль всего захода.
dh-aircraft-computer-bombs-no-pass = Бомбы — только на бреющем: задайте линию захода в интерфейсе полёта.
dh-aircraft-computer-cannon = Пушка: контейнеров { $pods }, снарядов { $rounds }. Попадание в { $lead } кл. впереди, разброс ±{ $spread }.
dh-aircraft-computer-cannon-armed = Пушка взведена — откроет огонь на бреющем.
dh-aircraft-computer-cannon-firing = Пушка ведёт огонь!
dh-aircraft-computer-guided = Управляемые: { $count }. До цели { $distance } из { $range } — { $ok ->
        [yes] в зоне пуска
       *[no] ВНЕ ЗОНЫ ПУСКА
    }.
dh-aircraft-computer-guided-no-target = Управляемые: { $count }. Выберите цель правым кликом по карте.
dh-aircraft-drop-salvo = Бомбы пошли: { $count }!
dh-aircraft-drop-tank-jettisoned = ПТБ сброшены: { $count }.
dh-aircraft-fire-salvo = Пуск: { $count }!

dh-aircraft-lift-console-no-lift = Лифт штурмовика не найден.
dh-aircraft-lift-console-unpowered = Компьютер обесточен.
dh-aircraft-lift-console-raising = Лифт поднимает штурмовик на палубу.
dh-aircraft-lift-console-raised = Лифт уже поднят.
dh-aircraft-lift-console-moving = Лифт ещё движется.

## Кабина «как криокапсула»
dh-aircraft-boarding = { CAPITALIZE($user) } забирается в кабину.
dh-aircraft-exiting = Вы открываете фонарь и выбираетесь из кабины…
dh-aircraft-cockpit-occupied = Кабина занята.

## Парк авиации и новое оружие (2026-12-03)
dh-aircraft-munition-name-antiradiation = ПРР
dh-aircraft-munition-name-bunkerbuster = бетонобойная бомба
dh-aircraft-munition-name-glidecluster = планирующая кассетная
dh-aircraft-munition-name-thermobaric = термобарическая ракета
dh-aircraft-munition-name-reconpod = контейнер разведки
dh-aircraft-munition-name-jammerpod = контейнер РЭБ
dh-aircraft-munition-not-allowed = На эту машину { $munition } не вешается.
dh-aircraft-pass-blocker-type = Эта машина на бреющий не ходит.
dh-aircraft-recon-pod-passive = Контейнер разведки работает сам, пока самолёт над полем боя.
dh-aircraft-jam-pod-not-airborne = Помехи ставятся только над полем боя.
dh-aircraft-jam-pod-empty = Контейнер РЭБ пуст.
dh-aircraft-jam-pod-on = Помехи поставлены на { $seconds } с: ПВО и рации под нами глохнут. Осталось постановок: { $left }.
dh-aircraft-fire-arm-no-emitter = У цели нет работающего ЭМ-источника — ПРР навести не на что.
dh-aircraft-fire-glide-needs-data = Планирующая кассетная — только по метке ЛЦУ или свежей отметке РЭР.
dh-aircraft-arm-lost = ПРР: источник замолчал, ракета потеряла цель.
dh-aircraft-missile-incoming = РАКЕТА! Попадание через { $seconds } с — ЛТЦ!
dh-aircraft-lift-one-out = Сначала опустите в ангар { $aircraft }: в воздухе — одна машина.
dh-aircraft-lift-ui-hangar = Ангар
dh-aircraft-lift-ui-raise = Поднять
dh-aircraft-lift-ui-lower = Опустить машину с лифта
dh-aircraft-lift-ui-empty = В ангаре пусто.
dh-aircraft-lift-ui-entry = { $state } · прочность { $integrity }/{ $max } · подвесок { $hardpoints } · { $role }
dh-aircraft-lift-ui-role-pass = бреющий и атмосфера
dh-aircraft-lift-ui-role-high = только атмосфера
dh-aircraft-weapons-pylon-jammer = { $slot } · контейнер РЭБ — { $charges } пост.
