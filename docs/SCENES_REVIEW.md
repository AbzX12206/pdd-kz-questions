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

## Ограничения проверки

- Проверка автоматическая. Человек, инструктор или носитель языка сцены не смотрел.
- Проверяющий сверял сцену с текстом вопроса и ответом, а сами вопросы — с ПДД. Ошибку в вопросе он мог не заметить.
- Генератор знает только то, что описано в JSON. Геометрия (повороты, полосы) упрощена: вид сверху без перспективы,
  машины — прямоугольники.
