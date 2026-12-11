## Сканирование и маскировка (переработка 2026-12-03)

## Генератор маскировочного поля и ЭМ-глушилка
dh-camo-field-fold-first = Сначала сверните генератор.
dh-camo-field-examine-on = Поле [color=#a8b88c]работает[/color], мощность: {$power}.
dh-camo-field-examine-off = Поле выключено. Мощность: {$power}.
dh-camo-field-examine-breached = [color=#ff5fd2]Поле пробито сканом — сейчас ничего не прячет.[/color]
dh-jammer-examine-on = Глушилка [color=#b98cff]работает[/color].
dh-jammer-examine-off = Глушилка выключена.
dh-camo-field-power-low = слабая
dh-camo-field-power-medium = средняя
dh-camo-field-power-high = максимальная
dh-camo-field-no-ground = Здесь не на что поставить.
dh-camo-field-deployed = {CAPITALIZE($user)} разворачивает генератор маскировочного поля.
dh-jammer-deployed = {CAPITALIZE($user)} разворачивает ЭМ-глушилку.
dh-camo-field-power-verb = Мощность: {$power}
dh-camo-field-power-set = Мощность поля: {$power}.
dh-camo-field-on-verb = Включить
dh-camo-field-off-verb = Выключить
dh-camo-field-fold-verb = Свернуть
dh-camo-field-on = Воздух вокруг генератора дрожит — поле поднято.
dh-camo-field-off = Поле гаснет.
dh-camo-field-no-battery = Батарея села или её нет.
dh-camo-field-depleted = Генератор поля пищит и гаснет: батарея села.
dh-jammer-on = Глушилка гудит.
dh-jammer-off = Глушилка затихает.
dh-jammer-no-battery = Батарея села или её нет.
dh-jammer-depleted = Глушилка затихает: батарея села.

## Карманный сканер
dh-pocket-scanner-on = Сканер щёлкает и включается.
dh-pocket-scanner-off = Сканер затихает.
dh-pocket-scanner-contact = ~{$distance} м
dh-pocket-scanner-anomaly = аномалия ~{$distance} м

## РЭБ
dh-ew-radio-jammed = В эфире — сплошные помехи.

## Пост РЭР
dh-ew-sender = РЭР авианосца
dh-ew-radar-sender = РЛС
dh-scan-sender = РЭР: широкий скан
dh-ew-status-radar = РЛС работает: пост на связи.
dh-ew-status-no-radar = РЛС не работает — пост слеп.
dh-ew-status-no-surface = Внизу нет поверхности для сканирования.
dh-ew-status-orbit = С орбиты над «{$surface}»: видно всю поверхность, но слабее.
dh-ew-status-orbit-arc = Покрытие орбиты: λ={$longitude}°, дуга {$arc}°.
dh-ew-status-atmosphere = В атмосфере «{$surface}»: скан сильнее и точнее, пробитие поля вдвое быстрее.
dh-ew-status-damaged = Мостик повреждён: разброс вдвое больше, мощность восстанавливается медленнее.
dh-ew-orbit-out-of-arc = Точка вне дуги покрытия орбиты авианосца.
dh-ew-log-orbit-out-of-arc = Отказ: точка вне дуги орбиты.
dh-ew-mode-wide = широкий скан
dh-ew-mode-sector = секторный скан
dh-ew-mode-point = точечный скан
dh-ew-detected-wide = Зафиксирован {$mode} противника по всей поверхности.
dh-ew-detected-sector = Зафиксирован {$mode} противника: район ({$x}, {$y}), {$direction} от РЛС, ~{$distance} м.
dh-ew-direction-n = к северу
dh-ew-direction-ne = к северо-востоку
dh-ew-direction-e = к востоку
dh-ew-direction-se = к юго-востоку
dh-ew-direction-s = к югу
dh-ew-direction-sw = к юго-западу
dh-ew-direction-w = к западу
dh-ew-direction-nw = к северо-западу
dh-ew-direction-here = прямо над нами
dh-ew-log-wide = Широкий скан: {$report}
dh-ew-log-sector = Сектор ({$x}, {$y}): {$report}
dh-ew-log-point = Точечный скан держится на ({$x}, {$y}).
dh-ew-log-point-stop = Точечный скан снят.
dh-ew-log-point-power = Точечный скан сорван: кончилась мощность.
dh-ew-log-breached = Маскировочное поле в ({$x}, {$y}) пробито!
dh-ew-breached-announce = Маскировочное поле противника в ({$x}, {$y}) пробито — сканы видят, что под ним.
dh-ew-log-jam = РЭБ ({$tier}) по ({$x}, {$y}) на {$seconds} с.
dh-ew-log-decoy = Ложные сигнатуры у ({$x}, {$y}).
dh-ew-tier-radio = Радио
dh-ew-tier-noise = Шум
dh-ew-tier-hard = Жёсткий
dh-ew-log-designate = Целеуказание: метка {$code} в ({$x}, {$y}).
dh-ew-log-designate-no-data = Нет данных скана рядом с точкой — целеуказание невозможно.
dh-ew-breach-progress = Пробитие поля: {$percent}%
dh-ew-breach-done = Поле пробито.
dh-ew-emitter-radar = ЭМ: РЛС
dh-ew-emitter-field = ЭМ: генератор поля
dh-ew-emitter-jammer = ЭМ: глушилка
dh-ew-emitter-scanner = ЭМ: сканер
dh-ew-emitter-radio = Радиопередача

## Отчёт скана
dh-scan-report-empty = позиции противника не обнаружены (возможна маскировка)
dh-scan-line = {$name}: ({$x}, {$y})
dh-scan-line-infantry = пехота поодиночке: {$count}
dh-scan-kind-anti-orbital = Бункер ПКО
dh-scan-kind-base = База Республики
dh-scan-kind-anti-air = Зенитка
dh-scan-kind-infantry = Скопление пехоты (~{$count})
dh-scan-kind-anomaly = Аномалия
dh-scan-kind-jamming = Помехи
dh-scan-kind-launch-aa = Пуск ПВО
dh-scan-kind-launch-ao = Пуск ПКО
dh-scan-kind-air = Воздушная цель: {$name}
dh-ew-being-scanned = В наушниках сухой треск: район сканируют.

## Тактическая карта
dh-tacmap-scan-sector = Скан противника: {$mode}
dh-tacmap-jam-zone = РЭБ ({$tier})
dh-tacmap-jam-bearing = Пеленг: РЭБ ({$tier})
dh-tacmap-bearing = ~{$distance} м

## Окно поста
dh-ew-ui-hint = Правый клик по карте — точка для скана и действий.
dh-ew-ui-power = Мощность
dh-ew-ui-power-value = {$power} / {$max} (+{$regen}/с)
dh-ew-ui-target = Точка
dh-ew-ui-target-point = ({$x}, {$y})
dh-ew-ui-target-none = не выбрана
dh-ew-ui-active = Сканирование
dh-ew-ui-support = Поддержка
dh-ew-ui-wide = Широкий скан ({$cost})
dh-ew-ui-sector = Секторный скан ({$cost})
dh-ew-ui-point = Точечный скан ({$cost})
dh-ew-ui-point-move = Перенести точечный скан
dh-ew-ui-point-stop = Снять
dh-ew-ui-passive-on = Пассивный перехват: ВКЛ
dh-ew-ui-passive-off = Пассивный перехват: выкл
dh-ew-ui-designate = Целеуказание ({$cost})
dh-ew-ui-jam-tier = Режим: {$tier} (сменить)
dh-ew-ui-jam = РЭБ ({$cost})
dh-ew-ui-decoy = Ложные цели ({$cost})
dh-ew-ui-log = Журнал
dh-ew-ui-log-empty = Записей пока нет.
