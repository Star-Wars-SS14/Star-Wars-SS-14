sw-zlevels-shaft-blocked = Шахта загорожена или уже изменилась.

sw-zlevels-nav-below = На этаж ниже
sw-zlevels-nav-above = На этаж выше
cmd-swzmap-desc = Открывает отдельные копии этажей для редактирования.
cmd-swzmap-help = Использование: swzmap <идентификатор стека>
cmd-swzmap-load-failed = Не удалось открыть этажи. Проверь файлы карт и совпадение координат их сеток.
cmd-swzmap-loaded = Этажи { $stack } открыты в редакторе. Используй Z ↓ и Z ↑; кнопка «Сохранить черновик» сохраняет все этажи вместе.

sw-zdraft-add-button = Создать Z↓
sw-zdraft-add-above-button = Создать Z↑
sw-zdraft-save-button = Сохранить черновик
sw-zdraft-open-button = Открыть черновик
sw-zdraft-working = Подождите…
sw-zdraft-added = Этаж создан
sw-zdraft-saved = Карта сохранена
sw-zdraft-opened = Карта открыта
sw-zdraft-no-save = По этому пути нет сохранения
sw-zdraft-not-owner = Это не ваш черновик
sw-zdraft-failure = Не удалось выполнить
sw-zdraft-throttled = Повторите через секунду

sw-zdraft-unsafe-round = Тестовые карты доступны только на выделенном тестовом сервере.
sw-zdraft-round-missing = По этому пути нет полной версии карты.
sw-zdraft-round-failed = Черновик не загрузился. Тестовая карта не запущена.
sw-zdraft-round-game = Тестовый раунд на сохранённой карте: { $map }.
sw-zdraft-round-scheduled = Сохранение «{ $path }» зафиксировано для следующей загрузки раунда на шаблоне { $map }.
sw-zdraft-round-cleared = Отменена подстановка тестовой карты.

cmd-swzdraftround-desc = Подставить сохранённую карту при следующей загрузке тестового раунда.
cmd-swzdraftround-help = swzdraftround <template> "<path>" [owner UUID] | swzdraftround clear

ent-SWZLadderDown = шахтная лестница
    .desc = По этой лестнице можно спуститься на этаж ниже.
    .suffix = Вниз
ent-SWZLadderUp = шахтная лестница
    .desc = По этой лестнице можно подняться на этаж выше.
    .suffix = Вверх
ent-SWZStairsDown = ступени для спуска
    .desc = Пройдите по ступеням в указанном направлении, подойдя со стороны входа, или нажмите на них оттуда пустой рукой.
    .suffix = Вниз
ent-SWZStairsUp = ступени для подъёма
    .desc = Пройдите по ступеням в указанном направлении, подойдя со стороны входа, или нажмите на них оттуда пустой рукой.
    .suffix = Вверх
ent-SWZShaftDown = спуск в шахту
    .desc = По этому проходу можно спуститься на этаж ниже.
ent-SWZShaftUp = выход из шахты
    .desc = По этому проходу можно подняться на этаж выше.
ent-SWZRiftRailing = ограждение разлома
    .desc = Прочное ограждение вдоль края открытой шахты.
ent-SWZExcavatableSoil = плотный грунт
    .desc = Плотный грунт, который можно расчистить лопатой.
ent-SWZTransmittedLight = проходящий свет
    .desc = Служебный источник света между этажами.

cmd-swztest-desc = Загружает отдельную двухэтажную карту для проверки раскопок.
cmd-swztest-help = swztest
cmd-swztest-player-only = Запустите swztest без аргументов от лица игрока на локальном тестовом сервере.
cmd-swztest-load-failed = Не удалось загрузить тестовую карту раскопок.
cmd-swztest-loaded = Тестовая карта раскопок загружена на карте { $map }. Откройте шахты в точках (3.5, 4.5) и (7.5, 4.5) или выберите другое место.
cmd-swzmappingview-desc = Открывает редактор карт после загрузки этажей для редактирования.
cmd-swzmappingview-help = swzmappingview