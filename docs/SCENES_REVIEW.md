# Независимая проверка сцен (0.5.0-pre1)

Сцена показывается в приложении, только если её проверил кто-то, кроме автора. Проверяющий — отдельный субагент
(программа, не человек). Он не писал сцены и видел только:

- текст вопроса, варианты и номер верного ответа;
- JSON сцены с `scene_check`;
- PNG, отрисованный из сгенерированного SVG.

Задача проверяющего:

1. сцена соответствует тексту вопроса (дорога, знаки, участники, их положение и направления);
2. верный ответ по рисунку однозначен, рисунок не подсказывает неверный вариант и не противоречит верному;
3. на рисунке ничего не скрыто и не обрезано.

Несоответствия возвращаются автору. После доработки сцена проверяется заново. Проверенная сцена получает
`scene_verified: true` и `verified_sha256`. Если позже изменить сцену или вопрос, CI потребует перепроверки.

## Круг 1: 8 ok, 4 на доработку

| Сцена | Замечание | Исправление |
|---|---|---|
| perekrestki-092 | Трамвай шёл по главной с юга, то есть справа от автомобиля. Неверный вариант «Оң жақтан жақындағаны» тогда указывал на трамвай и совпадал с верным ответом «Трамвай». | Трамвай идёт с севера (слева от автомобиля), 2.1 перенесён на северный въезд, кадр сдвинут. Теперь «справа» — это автомобиль. |
| perekrestki-100 | Стрелка поворота налево закрыта стрелкой прямо, наконечник не виден. | Генератор: стрелки поворотов и разворотов заканчиваются в 4 м от перекрёстка (прямо — в 8 м) и рисуются поверх прямых. |
| perekrestki-101 | То же: наконечник поворота скрыт под стрелкой прямо. | То же исправление генератора. |
| perekrestki-102 | То же для разворота. | То же исправление генератора. |

После правки генератора перерисованы все 12 сцен.

## Круг 2: 12 ok

| Сцена | Сложность | Итог | Что сверено (из отчёта проверяющего, англ.) |
|---|---|---|---|
| perekrestki-034 | 1 | ok | Re-checked PNG and JSON. Main road E-W; A on S arm (northbound lane) with 2.4 on its right, no arrow (direction not given); Б on E arm (westbound lane) with 2.1 on its right, left indicator on the south side; the left-turn arrow now ends 4 m into the S arm with a visible head, not over A. Only 'Б (main road)' follows (п. 101). |
| perekrestki-040 | 1 | ok | Equal roads, no signs. A from S straight N, Б from E (A's right) straight W; both arrows and heads visible, labels match. Б first (п. 103). |
| perekrestki-041 | 3 | ok | Equal roads. A from S straight N; Б from E (A's right) turning left to S with left indicator; Б's arrowhead now visible in the southbound lane of S arm, beside A, nothing hidden. Б first (п. 103); Б is not oncoming, so the left-turn distractors are wrong. |
| perekrestki-042 | 2 | ok | Unchanged. Equal roads, tram tracks W-E; car (no letters in question) from S straight N; tram from W (car's left) straight E, arrow visible. Tram has priority regardless of direction (п. 103, 2nd paragraph). |
| perekrestki-044 | 2 | ok | 'You' car (yellow outline) from S, left indicator, U-turn arrow now shorter with visible head back in the southbound lane; motorcycle from N (oncoming) with right indicator turning W, arrowhead visible. Driver yields to the motorcycle (п. 104). |
| perekrestki-092 | 1 | ok | Fully re-checked. Main road N-S with tram tracks (road.main N,S); tram now approaches from the NORTH in the west (southbound) half, 2.1 on the N arm on its right (west) side; arrow straight south, visible. Car on W arm in the eastbound (south) lane with 2.4 on its right (south side), no arrow (direction not given). View re-centred, junction, both vehicles and both signs in frame. For the car the tram is on the LEFT; option 2 'Оң жақтан жақындағаны' now designates the car (the car is on the tram's right), so it no longer coincides with the correct answer. Only 'Трамвай' is right under п. 101. scene_check matches the picture. |
| perekrestki-093 | 3 | ok | Main road S->W; 2.1+7.13 on S arm for A, 2.4+7.13 on N arm for Б, plates unchanged and correct for each driver's viewpoint. A's left-turn arrow now ends with a visible head in the westbound lane; Б's straight arrow crosses it, both heads visible. Б yields to A (п. 101/102). |
| perekrestki-096 | 1 | ok | T-junction, main W-E. A (2.4) turns right with right indicator; its shorter arrow is drawn above Б's straight arrow in the shared eastbound lane, and both heads are visible (A's head ahead of Б's). Б from W (A's left) on the main road with 2.1. A yields (п. 101). |
| perekrestki-100 | 3 | ok | Fully re-checked. Equal roads. A from S turning left (W) with left indicator; its arrow is now drawn above В's and ends 4 m into the W arm with a clearly visible blue head, in front of В's green head; Б from N straight S, head visible; В from E (A's right) straight W. Б is on В's right; A yields to oncoming Б (п. 104) and to В on its right (п. 103). Order Б, В, А is the only correct option; labels match. |
| perekrestki-101 | 3 | ok | Fully re-checked. Equal roads. A from S straight N, head visible; Б from N turning left (E) with left indicator on the correct side, its red arrow now drawn above В's green one with a visible head in the eastbound lane, in front of В's head; В from W (A's left) straight E. A first (nobody on its right, Б oncoming turns left), В yields to A, Б yields to oncoming A and to В on its right. Order А, В, Б; labels match. |
| perekrestki-102 | 3 | ok | Fully re-checked. Equal roads. A from S with left indicator; the U-turn arrow is now drawn above В's green arrow and its blue head is clearly visible in the southbound lane above В's green head, so the U-turn is readable. Б from E (A's right) straight W; В from N (oncoming) straight S. A yields to Б (п. 103) and to В (п. 104): 'Б-ға да, В-ға да' is the only correct option; labels match. |
| perekrestki-117 | 1 | ok | Unchanged. Car (no letters) from S straight N; motorcycle from W (car's left) straight E, arrows visible. The car is on the motorcycle's right, so the car goes first (п. 103). |

# Этап 3 (0.5.0-pre2): перекрёстки, приоритет, светофоры

Порядок тот же. Проверяющий каждого круга — новый субагент, который сцен не писал. Он открывал PNG при 100 % (640 пикселей,
как в приложении) и при 150 % (960) и получал легенду условных обозначений: ореол «вы», поворотники, лучи мигания,
дополнительная секция (яркая стрелка — включена, серая — выключена), машина с отрицательным `dist` уже на перекрёстке.
Сцены шли от простых к сложным: сначала по одной тестовой сцене на каждый тип светофора, потом простые, средние,
сложные.

С этого этапа в `verified_sha256` входит и хэш нарисованного SVG. Если изменить генератор, все сцены с изменённым
рисунком снова считаются непроверенными. Проверенные сцены 0.5.0-pre1, рисунок которых не изменился, переподписаны
без повторной проверки. perekrestki-044 и perekrestki-117 (увеличен мотоцикл) проверены заново.

## Круг 1: светофор, по сцене на тип

| Тип | Сцена | Итог |
|---|---|---|
| Обычный (красный, жёлтый, зелёный) | perekrestki-020 | ok |
| Жёлтый мигающий (лучи у лампы) | svetofor-012 | ok |
| Дополнительная секция направо, включена | svetofor-021 | ok |
| Дополнительная секция налево, включена | svetofor-017 | ok |
| Выключенный светофор | perekrestki-013 | ok |

Плюс perekrestki-044 и 117 (новый мотоцикл): ok. Рекомендации проверяющего, все выполнены: секция в 1,3 раза крупнее,
светофор ближе к перекрёстку, svetofor-012 — машина не у края, perekrestki-013 — знак позади машины, мотоцикл ещё
крупнее. Так как рисунок изменился, все 7 сцен проверены ещё раз (круг 2).

## Круг 2: повторная проверка круга 1, простые сцены, выключенная секция — 10 ok, 2 на доработку

ok: perekrestki-013, 020, 044, 055, 114, 117; svetofor-009, 012, 017, 021.

| Сцена | Замечание | Исправление |
|---|---|---|
| perekrestki-110 | Стоп-линия почти у края пересекаемой дороги, машина у самой линии, знак 2.5 вровень с ней: верный «перед 1.12» и неверные «у знака» и «у края проезжей части» — одно место. | Новое поле `stop_line_dist`: стоп-линия в 4 м от края. Машина позади знака: впереди по порядку знак, стоп-линия, край. |
| svetofor-020 (секция выключена) | Машина вровень со светофором, правый поворотник прижат к корпусу. | Машина отодвинута, кадр сдвинут. |

## Круг 3: средние сцены — 14 ok, 6 на доработку (два проверяющих)

ok: perekrestki-021, 026, 037, 049, 052, 054, 097, 098, 104, 108; svetofor-014, 020, 058, 061.

| Сцена | Замечание | Исправление |
|---|---|---|
| perekrestki-110 | Знак 2.5 вровень с задом машины, ответ виден сразу. | Машина в 15 м, за знаком. |
| perekrestki-058 | Проверяющий одобрил, но рисунок совпадал с 110, а 110 вернули. Не отмечена. | Тот же рисунок, что у исправленной 110; проверена в круге 4. |
| perekrestki-109 | Знак 2.4, линия 1.13 и перед машины в одном месте; 1.13 у самого края дороги; три мелких треугольника. | 1.13 в 3,5 м от края, треугольники на всю ширину полосы и длиннее, машина за знаком. |
| perekrestki-118 | Два пешехода слились в одно пятно, оба в дальней половине: полоса, куда поворачивает «вы», пуста. | Пешеходы разнесены, один прямо на пути поворота. |
| perekrestki-033 | Не видно, что правая полоса — для поворота; «вы» уже рядом со светофором. | Стрелки разметки (направо / прямо), светофор впереди машины. |
| perekrestki-043 | Южный трамвай обрезан; трамвай жёлтый, как ореол «вы». | Кадр сдвинут, трамваи красный и зелёный. |
| speczignaly-028 | Маячок полиции мелкий и сливается с синей полосой. | Генератор: маячок — крупная балка с белой каймой и лучами, полоса ниже. |

## Круг 4: сложные сцены и доработки круга 3 — 16 ok, 8 замечаний: 6 исправлены, 2 сцены сняты (три проверяющих)

ok: perekrestki-033, 038, 039, 056, 058, 094, 095, 099, 103, 107, 109, 110, 111, 118; svetofor-018, 059.

| Сцена | Замечание | Исправление |
|---|---|---|
| perekrestki-043 | Наконечник стрелки южного трамвая обрезан. | Кадр шире и сдвинут. |
| perekrestki-091 | Машина на главной ехала с востока — справа от трамвая, поэтому неверное «уступает тот, кто справа» давало тот же ответ. | Машина на главной — с запада (слева от трамвая), знак 2.1 дальше от угла; трамвай не обрезан. |
| speczignaly-005, 010 | Зелёный светофор поперечной дороги стоял у угла рядом со скорой и читался как её сигнал; в 010 поток мало похож на плотный. | Светофоры поперечной дороги убраны (сигнал скорой — свой, красный); в 010 по три машины с каждой стороны. |
| speczignaly-023 | Грузовик обрезан, кузов белый, хотя по описанию оранжевый. | Генератор: грузовик с заданным цветом окрашен целиком; кадр сдвинут. |
| speczignaly-028 | Балка маячка на лобовом стекле: не видно, куда едет полиция. | Маячок посередине крыши, стекло видно; стрелка движения. |
| perekrestki-022, perekrestki-115 | Машины, уже стоящие на перекрёстке для поворота налево, торчат из него; стрелка поворота проходит по встречной машине. | Не исправлены: перекрёсток генератора для этого мал. Сцены удалены, вопросы — в [SCENES_SKIPPED.md](SCENES_SKIPPED.md). |

## Круг 5: доработки круга 4 — 6 ok

ok: perekrestki-043, 091; speczignaly-005, 010, 023, 028. Мелкие замечания без влияния на ответ: в 091 переднее и
заднее стёкла машины почти одинаковы; в 010 у чёрной машины плохо видны стёкла; в 023 у снегоуборочной машины нет
отвала (тип машины назван в вопросе, рисунок ему не противоречит), оранжевый маячок на оранжевом кузове малоконтрастен.

## Итог этапа 3

- Готово и проверено: **44** новые сцены (perekrestki — 30, svetofor — 10, speczignaly — 4) плюс 2 перепроверенные
  сцены 0.5.0-pre1 (044, 117). Всего в приложении **56** сцен.
- Снято после проверки: 2 (perekrestki-022, 115). Не рисовались: см. [SCENES_SKIPPED.md](SCENES_SKIPPED.md).
- Человеческая выборочная проверка: [SCENES_FOR_HUMAN_REVIEW.md](SCENES_FOR_HUMAN_REVIEW.md).


## Ограничения проверки

- Проверка автоматическая. Человек, инструктор или носитель языка сцены не смотрел.
- Проверяющий сверял сцену с текстом вопроса и ответом, а сами вопросы — с ПДД. Ошибку в вопросе он мог не заметить.
- Генератор знает только то, что описано в JSON. Геометрия (повороты, полосы) упрощена: вид сверху без перспективы,
  машины — прямоугольники.
