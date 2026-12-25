#pragma once

#include <Arduino.h>

// The page of the controller: everything needed without the app, in one file and without
// anything from the internet, so it also works in the controller's own network. It talks to
// the API in web.cpp. Only the scan of the tree needs the app.
static const char kWebPage[] PROGMEM = R"HTML(<!doctype html>
<html lang="en">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width,initial-scale=1">
<link rel="icon" href="data:image/svg+xml,%3Csvg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 64 64'%3E%3Cdefs%3E%3ClinearGradient id='amber' gradientUnits='userSpaceOnUse' x1='8' y1='30' x2='34' y2='60'%3E%3Cstop offset='0' stop-color='%23FFCE6B'/%3E%3Cstop offset='1' stop-color='%23F08A00'/%3E%3C/linearGradient%3E%3ClinearGradient id='fir' gradientUnits='userSpaceOnUse' x1='17.1' x2='46.9'%3E%3Cstop offset='0' stop-color='%230F5A37'/%3E%3Cstop offset='.4' stop-color='%23259E63'/%3E%3Cstop offset='1' stop-color='%230F5A37'/%3E%3C/linearGradient%3E%3ClinearGradient id='light' x1='.12' x2='.99'%3E%3Cstop offset='0' stop-color='%23D97F06'/%3E%3Cstop offset='.42' stop-color='%23FFCE6B'/%3E%3Cstop offset='1' stop-color='%23D97F06'/%3E%3C/linearGradient%3E%3CradialGradient id='star' gradientUnits='userSpaceOnUse' cx='32' cy='10.4' r='2.8'%3E%3Cstop offset='0' stop-color='%23FFF7E3'/%3E%3Cstop offset='.55' stop-color='%23FFC95C'/%3E%3Cstop offset='1' stop-color='%23FFB43C'/%3E%3C/radialGradient%3E%3CclipPath id='cone'%3E%3Cpath d='M32 10.4L46.9 42.9A14.9 3.3 0 0 1 17.1 42.9Z'/%3E%3C/clipPath%3E%3C/defs%3E%3Cpath d='M7.5 18L7.5 13.5A6 6 0 0 1 13.5 7.5L18 7.5M46 7.5L50.5 7.5A6 6 0 0 1 56.5 13.5L56.5 18M56.5 46L56.5 50.5A6 6 0 0 1 50.5 56.5L46 56.5' fill='none' stroke='%238A98A6' stroke-width='4.6' stroke-linecap='round'/%3E%3Cpath d='M7.5 27.5L7.5 50.5A6 6 0 0 0 13.5 56.5L36.5 56.5' fill='none' stroke='url(%23amber)' stroke-width='6.6' stroke-linecap='round'/%3E%3Cpath d='M32 45.1V48' stroke='%239A6432' stroke-width='4.7' stroke-linecap='round'/%3E%3Cpath d='M32 10.4L46.9 42.9A14.9 3.3 0 0 1 17.1 42.9Z' fill='url(%23fir)' stroke='url(%23fir)' stroke-width='1.8' stroke-linejoin='round'/%3E%3Cg clip-path='url(%23cone)'%3E%3Cpath d='M18.8 39.2C18.8 39.4 21.7 39.6 25.7 39.3C29.6 39 34.5 38.2 37.8 37C41.1 35.8 42.8 34.2 42.3 32.8L44.5 37.5C45.1 39.3 43.1 41.2 39 42.6C35 44.1 29.1 45.1 24.3 45.5C19.5 45.8 16 45.6 15.9 45.3Z' fill='url(%23light)'/%3E%3Cpath d='M23.8 28.1C23.9 28.3 25.7 28.4 28.1 28.2C30.5 28.1 33.5 27.6 35.6 26.8C37.6 26.1 38.7 25.1 38.4 24.2L39.7 27.1C40.1 28.2 38.8 29.4 36.4 30.3C33.9 31.2 30.2 31.8 27.3 32C24.3 32.3 22.1 32.1 22.1 31.9Z' fill='url(%23light)'/%3E%3Cpath d='M27 21.4C27 21.5 28.1 21.5 29.6 21.4C31.1 21.3 32.9 21 34.2 20.5C35.5 20.1 36.1 19.5 35.9 18.9L36.8 20.7C37 21.4 36.2 22.1 34.7 22.7C33.2 23.2 30.9 23.6 29.1 23.8C27.2 23.9 25.9 23.8 25.9 23.7Z' fill='url(%23light)'/%3E%3Cpath d='M28.9 17.2C28.9 17.2 29.6 17.3 30.5 17.2C31.4 17.1 32.6 16.9 33.4 16.7C34.1 16.4 34.5 16 34.4 15.7L34.9 16.8C35.1 17.2 34.6 17.6 33.7 18C32.7 18.3 31.3 18.6 30.2 18.6C29.1 18.7 28.2 18.7 28.2 18.6Z' fill='url(%23light)'/%3E%3Cg fill='%23FFF6E0'%3E%3Ccircle cx='18.1' cy='42.3' r='1'/%3E%3Ccircle cx='21.2' cy='42.4' r='1.3'/%3E%3Ccircle cx='26.2' cy='42.1' r='1.5'/%3E%3Ccircle cx='32' cy='41.3' r='1.5'/%3E%3Ccircle cx='37.4' cy='40' r='1.4'/%3E%3Ccircle cx='41.4' cy='38.3' r='1.2'/%3E%3Ccircle cx='43.3' cy='36.3' r='.8'/%3E%3Ccircle cx='23.4' cy='30.1' r='.6'/%3E%3Ccircle cx='25.3' cy='30.2' r='.8'/%3E%3Ccircle cx='28.4' cy='30' r='.9'/%3E%3Ccircle cx='32' cy='29.5' r='1'/%3E%3Ccircle cx='35.3' cy='28.7' r='.9'/%3E%3Ccircle cx='37.8' cy='27.6' r='.7'/%3E%3Ccircle cx='39' cy='26.4' r='.5'/%3E%3Ccircle cx='26.7' cy='22.5' r='.4'/%3E%3Ccircle cx='27.9' cy='22.6' r='.5'/%3E%3Ccircle cx='29.8' cy='22.5' r='.6'/%3E%3Ccircle cx='32' cy='22.2' r='.6'/%3E%3Ccircle cx='34.1' cy='21.7' r='.5'/%3E%3Ccircle cx='35.6' cy='21' r='.4'/%3E%3Ccircle cx='36.3' cy='20.3' r='.3'/%3E%3Ccircle cx='28.7' cy='17.9' r='.2'/%3E%3Ccircle cx='29.5' cy='17.9' r='.3'/%3E%3Ccircle cx='30.6' cy='17.9' r='.4'/%3E%3Ccircle cx='32' cy='17.7' r='.4'/%3E%3Ccircle cx='33.3' cy='17.4' r='.3'/%3E%3Ccircle cx='34.2' cy='17' r='.3'/%3E%3Ccircle cx='34.7' cy='16.5' r='.2'/%3E%3C/g%3E%3C/g%3E%3Ccircle cx='32' cy='10.4' r='4.5' fill='%23FFB43C' fill-opacity='.3'/%3E%3Ccircle cx='32' cy='10.4' r='2.8' fill='url(%23star)'/%3E%3C/svg%3E">
<title>Luminance</title>
<style>
:root{--bg:#0d1216;--card:#151c22;--line:#26313a;--field:#1c252d;--text:#eaf0f3;--dim:#94a3ad;--accent:#ffb43c;--deep:#3a2c12;--edge:#6b5020;--bad:#ff7a6b}
*{box-sizing:border-box}
body{margin:0;background:var(--bg);color:var(--text);font:16px/1.45 system-ui,-apple-system,"Segoe UI",Roboto,sans-serif}
main{max-width:560px;margin:0 auto;padding:16px;display:flex;flex-direction:column}
header{display:flex;align-items:center;gap:12px;margin:4px 0 6px}
header img{flex:none}
header div{flex:1;min-width:0}
h1{font-size:22px;margin:0;font-weight:600;letter-spacing:-.01em;overflow:hidden;text-overflow:ellipsis;white-space:nowrap}
h2{font-size:13px;letter-spacing:.08em;text-transform:uppercase;color:var(--dim);margin:0 0 12px;font-weight:600}
section{background:var(--card);border:1px solid var(--line);border-radius:14px;padding:16px;margin:8px 0}
section.first{order:-1;border-color:var(--edge)}
header{order:-2}
p{margin:6px 0}
.dim{color:var(--dim);font-size:14px}
.bad{color:var(--bad)}
label{display:flex;flex-wrap:wrap;align-items:center;justify-content:space-between;gap:6px 12px;margin:10px 0}
label>span{flex:1 1 130px}
.ctl{display:flex;align-items:center;gap:8px}
.unit{min-width:46px;color:var(--dim);font-size:14px;font-variant-numeric:tabular-nums}
input,select,button{font:inherit;color:var(--text);background:var(--field);border:1px solid var(--line);border-radius:9px;padding:8px 10px;max-width:100%}
input[type=number]{width:100px}
input[type=time]{width:145px;color-scheme:dark}
input[type=text],input[type=password],input[type=file]{width:100%}
input[type=range]{flex:1;width:170px;min-width:0;padding:0;accent-color:var(--accent)}
input[type=checkbox]{width:22px;height:22px;accent-color:var(--accent)}
input[type=color]{width:64px;height:36px;padding:3px}
button{cursor:pointer;background:var(--deep);border-color:var(--edge)}
button:active{background:#554019}
button.plain{background:var(--field);border-color:var(--line)}
button:disabled{opacity:.5}
.row{display:flex;gap:10px;flex-wrap:wrap;margin:10px 0}
.row button{flex:1 1 130px}
#power{width:64px;height:64px;border-radius:50%;font-size:26px;line-height:1;padding:0;flex:none}
#power.on{background:var(--accent);color:#2a1c00;border-color:var(--accent)}
.top{display:flex;align-items:center;gap:16px}
.top>div{flex:1;min-width:0}
.big{font-size:18px}
#tree{display:block;margin:12px auto 0;width:100%;max-width:300px;height:300px}
.swatch{height:8px;border-radius:4px;flex:1 1 100%}
#favs{display:grid;grid-template-columns:1fr 1fr;gap:0 16px}
#favs label{justify-content:flex-start;flex-wrap:nowrap;margin:5px 0;font-size:14px}
#films{display:grid;grid-template-columns:repeat(auto-fill,minmax(64px,1fr));gap:8px;margin:12px 0}
#films button{aspect-ratio:1;padding:6px;background:#050709;border-color:var(--line);font-size:28px;line-height:1;display:grid;place-items:center;overflow:hidden}
#films button.on{border-color:var(--accent);box-shadow:0 0 0 1px var(--accent)}
#films img{width:100%;height:100%;object-fit:contain;image-rendering:pixelated}
summary{cursor:pointer;margin:10px 0}
#lang{display:flex;gap:4px;flex:none}
#lang button{padding:2px 9px;font-size:13px;background:transparent;border-color:var(--line);color:var(--dim)}
#lang button.on{background:var(--deep);border-color:var(--edge);color:var(--text)}
#toast{position:fixed;left:50%;bottom:18px;transform:translateX(-50%);background:#2b2212;border:1px solid var(--edge);border-radius:10px;padding:8px 16px;opacity:0;transition:opacity .25s;pointer-events:none;max-width:92vw}
#toast.show{opacity:1}
[hidden]{display:none!important}
</style>
</head>
<body>
<main>
<header>
<img id="logo" width="44" height="44" alt="">
<div><h1 id="title">Luminance</h1><p class="dim" id="sub" style="margin:0"></p></div>
<div id="lang" style="flex:none" role="group" aria-label="Language"><button data-lang="en" onclick="setLanguage('en')">EN</button><button data-lang="uk" onclick="setLanguage('uk')">UA</button></div>
</header>

<section>
<div class="top">
<button id="power" onclick="set({on: values.on ? 0 : 1})" aria-label="On and off">&#x23FB;</button>
<div>
<p class="big" id="state" style="margin-top:0">&hellip;</p>
<div class="ctl"><input id="brightness" type="range" min="1" max="100" aria-label="Brightness" style="flex:1;width:auto" oninput="set({brightness: +this.value})"><span class="unit" id="brightnessUnit"></span></div>
</div>
</div>
<canvas id="tree" width="600" height="600" onclick="live = !live" aria-hidden="true"></canvas>
<p class="dim" id="needs"></p>
</section>

<section>
<h2 data-t>Effect</h2>
<label><span data-t>Effect</span><select id="effect" onchange="chooseEffect(this.value)"></select></label>
<div id="params"></div>
<input id="photo" type="file" accept="image/*" onchange="addFilm(this)" hidden>
<div class="row"><button class="plain" data-t onclick="resetEffect()">Back to the original values</button></div>
</section>

<section>
<h2 data-t>By itself</h2>
<div id="auto"></div>
<details><summary data-t>Favourites</summary><div id="favs"></div></details>
</section>

<section>
<h2 data-t>Positions of the LEDs</h2>
<p id="layout"></p>
<div id="guess"></div>
<div class="row"><button class="plain" data-t onclick="show('band')">Rising band of light</button><button class="plain" data-t onclick="show('none')">Stop</button></div>
<p class="dim" data-t>The band must climb evenly from the bottom to the top, then go once round the tree.</p>
</section>

<section>
<h2 data-t>LED string and power</h2>
<div id="string"></div>
<div class="row"><button class="plain" data-t onclick="show('order')">Show first and last LED</button><button class="plain" data-t onclick="show('none')">Stop</button></div>
<p class="dim" data-t>The first three LEDs must be red, green and blue, and the last one white. Otherwise change the order of colours or the number of LEDs.</p>
<p class="dim" data-t>Power supply: its rating in mA. The picture is dimmed when it would need more.</p>
</section>

<section id="wifi">
<h2 data-t>Wi-Fi</h2>
<p id="wifiState"></p>
<div id="wifiForm">
<label><span data-t>Network</span><select id="wifiList" onchange="$('wifiName').value = this.value"></select></label>
<label><span data-t>Network name</span><input id="wifiName" type="text" maxlength="32" autocapitalize="off" autocomplete="off"></label>
<label><span data-t>Password</span><input id="wifiPass" type="password" maxlength="63" autocomplete="off"></label>
<div class="row"><button data-t id="wifiJoin" onclick="joinWifi()">Connect</button><button class="plain" data-t onclick="search()">Search again</button></div>
<p class="dim" data-t>The controller uses 2.4 GHz. Networks that only exist at 5 GHz do not appear.</p>
</div>
<p class="dim" id="own"></p>
<div class="row"><button class="plain" data-t id="alone" onclick="setAlone(1)">Use without home Wi-Fi</button><button class="plain" data-t id="another" onclick="anotherWifi()">Another network</button><button class="plain" data-t id="forget" onclick="forgetWifi()">Forget this network</button></div>
</section>

<section>
<h2 data-t>System</h2>
<label><span data-t>Name</span><input id="name" type="text" maxlength="40" onchange="saveText('name', this.value)"></label>
<label><span data-t>Time zone</span><span class="ctl" style="flex-wrap:wrap;justify-content:space-between"><small id="zone" class="dim"></small><button class="plain" data-t onclick="saveText('timeZone', zoneRule())">As on this device</button></span></label>
<p class="dim" id="sys"></p>
<label><span><span data-t>New firmware</span> <small class="dim">(Luminance_&hellip;.bin)</small></span><input id="fw" type="file" accept=".bin" style="width:200px"></label>
<div class="row"><button data-t onclick="update()">Install</button><button class="plain" data-t onclick="restart()">Restart</button><button class="plain" data-t onclick="forgetAll()">Forget everything</button></div>
</section>
</main>
<div id="toast"></div>

<script>
const $ = id => document.getElementById(id);
const HEAD = {'X-Requested-With': 'luminance'};
$('logo').src = document.querySelector('link[rel=icon]').href;

// ---- language ----
// The page is written in English. UK translates every English text to Ukrainian; a text
// missing from it is shown in English. {0}, {1}... stand for numbers and names filled in.
const UK = {
  'Effect': 'Ефект', 'By itself': 'Автоматично', 'Favourites': 'Улюблені ефекти',
  'Back to the original values': 'Повернути початкові значення',
  'Positions of the LEDs': 'Розташування світлодіодів',
  'Rising band of light': 'Смуга світла знизу вгору', 'Stop': 'Зупинити',
  'The band must climb evenly from the bottom to the top, then go once round the tree.': 'Смуга має рівномірно піднятися знизу вгору, а потім один раз обійти ялинку.',
  'LED string and power': 'Гірлянда та живлення',
  'Show first and last LED': 'Показати перший і останній',
  'The first three LEDs must be red, green and blue, and the last one white. Otherwise change the order of colours or the number of LEDs.': 'Перші три світлодіоди мають бути червоним, зеленим і синім, а останній — білим. Якщо ні, змініть порядок кольорів або кількість світлодіодів.',
  'Power supply: its rating in mA. The picture is dimmed when it would need more.': 'Блок живлення: його номінальний струм у мА. Якщо зображенню потрібно більше, яскравість зменшується.',
  'Network': 'Мережа', 'Network name': 'Назва мережі', 'Password': 'Пароль', 'Connect': 'Підключитися', 'Search again': 'Шукати знову',
  'The controller uses 2.4 GHz. Networks that only exist at 5 GHz do not appear.': 'Контролер працює на частоті 2,4 ГГц. Мереж, доступних лише на 5 ГГц, у списку немає.',
  'Use without home Wi-Fi': 'Користуватися без домашнього Wi-Fi', 'Forget this network': 'Забути цю мережу', 'Another network': 'Інша мережа',
  'System': 'Система', 'Name': 'Назва', 'Time zone': 'Часовий пояс', 'As on this device': 'Як на цьому пристрої',
  'New firmware': 'Нова прошивка', 'Install': 'Встановити', 'Restart': 'Перезапустити', 'Forget everything': 'Забути все',

  // settings
  'On and off by the clock': 'Вмикати й вимикати за годинником', 'On at': 'Увімкнути о', 'Off at': 'Вимкнути о',
  'Change the effects in turn': 'Змінювати ефекти по черзі', 'Next effect every': 'Новий ефект кожні', 'Blending from one to the next': 'Перехід між ефектами',
  'Number of LEDs': 'Кількість світлодіодів', 'Order of colours': 'Порядок кольорів', 'Data pin': 'Пін даних', 'Power supply': 'Блок живлення',
  'Windings round the tree': 'Витків навколо ялинки',
  's': 'с', 'ms': 'мс', 'mA': 'мА',

  // effects
  'Colours': 'Кольори', 'Turning': 'Обертання', 'Moving': 'Рух', 'Nature': 'Природа', 'Sparkle': 'Мерехтіння', 'Pictures': 'Зображення',
  'One colour': 'Один колір', 'Gradient': 'Градієнт', 'Flag': 'Прапор', 'Candy cane': 'Льодяник', 'Rainbow spiral': 'Спіраль',
  'Double helix': 'Подвійна спіраль', 'Lighthouse': 'Маяк', 'Colour waves': 'Кольорові хвилі', 'Colour wipe': 'Зміна кольорів', 'Rising rings': 'Кільця вгору',
  'Ripples': 'Кола на воді', 'Sweeping plane': 'Рухома площина', 'Snowfall': 'Снігопад', 'Meteor shower': 'Метеорний дощ', 'Fire': 'Вогонь',
  'Aurora': 'Полярне сяйво', 'Lava': 'Лава', 'Twinkle': 'Миготіння', 'Glitter': 'Іскри', 'Fireworks': 'Феєрверк', 'Picture': 'Малюнок', 'Text': 'Текст',
  // ... their parameters
  'Speed': 'Швидкість', 'Colour': 'Колір', 'Breathing': 'Дихання', 'Palette': 'Палітра', 'Direction': 'Напрямок', 'Spread': 'Розтяг', 'Top': 'Угорі',
  'Second': 'Другий', 'Third': 'Третій', 'Stripes': 'Смуги', 'Waves': 'Хвилі', 'Stripe': 'Смуга', 'Ground': 'Тло', 'Turns': 'Оберти', 'Width': 'Ширина',
  'Softness': 'М’якість', 'Arms': 'Гілки спіралі', 'Climbing': 'Догори', 'Sinking': 'Донизу', 'Beam': 'Промінь', 'Beams': 'Промені', 'Tail': 'Хвіст',
  'Colour spread': 'Розтяг кольорів', 'Turns round the tree': 'Оберти навколо ялинки', 'Rings': 'Кільця', 'Size': 'Розмір', 'Flakes': 'Сніжинки',
  'Number of flakes': 'Кількість сніжинок', 'Columns': 'Стовпці', 'Height of the flames': 'Висота полум’я', 'Detail': 'Деталі', 'Curtains': 'Завіси',
  'Size of the patches': 'Розмір плям', 'Density': 'Густота', 'Sparks': 'Іскри', 'Background': 'Тло', 'Height': 'Висота', 'Pulse': 'Пульс', 'Seen from': 'Видно',
  'up': 'вгору', 'down': 'вниз', 'around': 'по колу', 'left to right': 'зліва направо', 'inside out': 'від стовбура назовні',
  'Own pictures': 'Власні малюнки', 'Example': 'Приклад', 'Add a picture': 'Додати малюнок', 'Delete this picture': 'Видалити цей малюнок', 'Delete this picture?': 'Видалити цей малюнок?',
  'Simple subjects on an even background look best; of an animation only the first picture is taken. The app can also draw and animate.':
    'Найкраще виглядають прості предмети на рівному тлі; з анімації береться лише перший кадр. У застосунку можна також малювати й анімувати.',
  'heart': 'серце', 'star': 'зірка', 'snowflake': 'сніжинка', 'tree': 'ялинка', 'smiley': 'усмішка', 'bell': 'дзвоник',
  'front and back': 'спереду й ззаду', 'front only': 'лише спереду', 'all sides': 'з усіх боків',
  // ... and palettes
  'Rainbow': 'Веселка', 'Party': 'Свято', 'Christmas': 'Різдво', 'Red and white': 'Червоне й біле', 'Emerald': 'Смарагд', 'Sunset': 'Захід сонця',
  'Pink splash': 'Рожевий сплеск', 'Landscape': 'Пейзаж', 'Lagoon': 'Лагуна', 'Violet': 'Фіалка', 'Northern lights': 'Північне сяйво', 'Frost': 'Іній',
  'Candle': 'Свічка', 'Blue and yellow': 'Синє й жовте',

  // state
  'Off': 'Вимкнено', 'Scan in progress': 'Триває сканування', 'A picture is being drawn': 'Малюється малюнок', 'Test picture': 'Перевірка', 'No answer from the controller…': 'Контролер не відповідає…',
  'About {0} A of {1} A': 'Близько {0} А з {1} А', ', dimmed to stay within the power supply': ', приглушено до можливостей блока живлення',
  'This effect needs the positions of the LEDs. Scan the tree with the app.': 'Цьому ефекту потрібне розташування світлодіодів. Відскануйте ялинку в застосунку.',
  'The timer waits for the time.': 'Таймер чекає на точний час.',
  'The tree has not been scanned yet. The positions are guessed from the order on the string: effects from bottom to top work, turning ones only roughly.':
    'Ялинку ще не відскановано. Розташування припущено за порядком у гірлянді: ефекти знизу вгору працюють, а обертання — лише приблизно.',
  'Scanned from the front. Height and side are measured, the depth is an estimate.': 'Відскановано спереду. Висоту й бік виміряно, глибину оцінено.',
  'Scanned from several sides.': 'Відскановано з кількох боків.',
  'Forget the scan': 'Забути сканування',

  // Wi-Fi
  'Connected to “{0}”, signal {1} dBm': 'Підключено до «{0}», сигнал {1} дБм',
  'Address: http://{0} or http://{1}.local': 'Адреса: http://{0} або http://{1}.local',
  'Choose your home network. The tree then works with the app and this page from everywhere in the house.': 'Виберіть домашню мережу. Тоді ялинкою можна керувати із застосунку й цієї сторінки в усьому домі.',
  'Looking for “{0}”…': 'Пошук мережі «{0}»…',
  'Trying to join “{0}”…': 'Підключення до «{0}»…',
  'It works. The tree is now at {0}. Connect this phone to your home network again and open that address, or use the app.': 'Працює. Ялинка тепер за адресою {0}. Знову підключіть телефон до домашньої мережі й відкрийте цю адресу або скористайтеся застосунком.',
  'The password was not right.': 'Неправильний пароль.',
  'This network was not found. Is the name right, and is it a 2.4 GHz network?': 'Мережу не знайдено. Чи правильна назва, і чи це мережа 2,4 ГГц?',
  'The router gave no address. Try once more, or restart the router.': 'Роутер не надав адреси. Спробуйте ще раз або перезапустіть роутер.',
  'The router refused the connection.': 'Роутер відхилив з’єднання.',
  'Used without home Wi-Fi.': 'Працює без домашнього Wi-Fi.',
  'The controller’s own network: “{0}”, password {1}. It opens by itself when the home network is gone for some minutes, and for ten minutes when the BOOT button is held for three seconds.':
    'Власна мережа контролера: «{0}», пароль {1}. Вона з’являється сама, коли домашньої мережі немає кілька хвилин, а також на десять хвилин, якщо тримати кнопку BOOT три секунди.',
  'Searching…': 'Пошук…', 'Choose a network': 'Виберіть мережу', 'None found': 'Мереж не знайдено', 'dBm': 'дБм',
  'Enter the network name': 'Введіть назву мережі', 'A Wi-Fi password has at least 8 characters': 'Пароль Wi-Fi має щонайменше 8 символів',

  // system
  'power-up': 'увімкнення живлення', 'a restart': 'перезапуск', 'a crash': 'збій', 'a hang': 'зависання', 'a drop in the supply voltage': 'просідання напруги живлення', 'something unknown': 'невідома причина',
  'Version {0}, running for {1} h {2} min, last started by {3}. {4} pictures per second. Free memory {5} kB.': 'Версія {0}, працює {1} год {2} хв, причина останнього запуску: {3}. {4} кадрів за секунду. Вільна пам’ять: {5} КБ.',

  // messages
  'Saved': 'Збережено', 'Restarting…': 'Перезапуск…', 'Choose the firmware file first': 'Спочатку виберіть файл прошивки', 'Uploading {0} %': 'Передавання: {0} %',
  'Installed. Restarting…': 'Встановлено. Перезапуск…', 'Update failed': 'Не вдалося оновити', 'Upload failed': 'Не вдалося передати файл', 'Error {0}': 'Помилка {0}',
  'Forget the home network?': 'Забути домашню мережу?', 'Forget the scan of the tree?': 'Забути сканування ялинки?',
  'Settings, Wi-Fi, the scan of the tree and your pictures will be erased. Continue?': 'Налаштування, Wi-Fi, сканування ялинки й ваші малюнки буде стерто. Продовжити?',
  'The controller’s network now needs the password {0}. Write it down before you continue.': 'Тепер мережа контролера потребує пароля {0}. Запишіть його, перш ніж продовжити.',
  'This file cannot be read as a picture.': 'Цей файл не вдалося прочитати як зображення.', 'The picture is empty.': 'Зображення порожнє.',
  'The picture could not be stored.': 'Не вдалося зберегти малюнок.', 'The picture was damaged on the way.': 'Малюнок пошкоджено під час передавання.',
  'Changes are only accepted from the Luminance page or app.': 'Зміни приймаються лише зі сторінки або застосунку Luminance.',
  'The network name must have 1 to 32 characters.': 'Назва мережі має містити від 1 до 32 символів.', 'A Wi-Fi password has 8 to 63 characters.': 'Пароль Wi-Fi має містити від 8 до 63 символів.',
  'The firmware file did not arrive completely.': 'Файл прошивки надійшов не повністю.', 'No firmware file in the request.': 'У запиті немає файлу прошивки.', 'Could not start the update.': 'Не вдалося розпочати оновлення.',
  'The name must have 1 to 48 bytes.': 'Назва має бути не порожня й не надто довга.', 'This pin cannot be used.': 'Цей пін не можна використати.',
};

const LANGS = ['en', 'uk'];
let lang = localStorage.getItem('luminanceLang');
if (!LANGS.includes(lang)) lang = /^uk\b/i.test(navigator.language || '') ? 'uk' : 'en';
const locale = () => lang === 'uk' ? 'uk-UA' : 'en-GB';
const t = (text, ...args) => (lang === 'uk' && UK[text] !== undefined ? UK[text] : text).replace(/\{(\d)\}/g, (_, i) => args[i]);
const decimal = x => x.toLocaleString(locale(), {minimumFractionDigits: 1, maximumFractionDigits: 1});

// Texts fixed in the page carry data-t; their English is kept the first time and translated
// from on every switch.
function setLanguage(next) {
  lang = next;
  localStorage.setItem('luminanceLang', lang);
  document.documentElement.lang = lang;
  for (const el of document.querySelectorAll('[data-t]')) {
    if (!el.dataset.t) el.dataset.t = el.textContent.trim();
    el.textContent = t(el.dataset.t);
  }
  for (const b of document.querySelectorAll('#lang button')) b.className = b.dataset.lang === lang ? 'on' : '';
  if (settings) buildSettings();
  if (effects) buildEffects();
  if (status) showStatus(status);
  if (networks) listNetworks();
}

let toastTimer;
function toast(text, bad) {
  const el = $('toast');
  el.textContent = text;
  el.className = 'show' + (bad ? ' bad' : '');
  clearTimeout(toastTimer);
  toastTimer = setTimeout(() => el.className = '', bad ? 5000 : 1500);
}

// ---- talking to the controller ----
async function call(path, body, method) {
  const file = body instanceof FormData;
  const options = !body && !method ? {cache: 'no-store'} : {method: method || 'POST', headers: HEAD, body: file || !body ? body : new URLSearchParams(body)};
  if (AbortSignal.timeout) options.signal = AbortSignal.timeout(file ? 30000 : 8000);  // not known to old browsers
  const response = await fetch(path, options).catch(() => { throw new Error(t('No answer from the controller…')); });
  if (!response.ok) throw new Error(t(await response.text()) || t('Error {0}', response.status));
  return response.json();
}
const post = (path, body, done) => call(path, body).then(r => { if (done) toast(done); return r; }).catch(e => toast(e.message, true));

// For sliders: while one change is on its way the next ones are collected, so the controller
// always gets the newest value and is never flooded.
let busy = false, waiting = {};
async function change(path, body) {
  waiting[path] = {...waiting[path], ...body};
  if (busy) return;
  busy = true;
  while (Object.keys(waiting).length) {
    const [next, data] = Object.entries(waiting)[0];
    delete waiting[next];
    try {
      const r = await call(next, data);
      if (r.rev) rev = r.rev;
      if (r.values) { settings = r; values = r.values; showLight(); }
    } catch (e) { toast(e.message, true); loadAll(); }
  }
  busy = false;
}
function set(body) {
  Object.assign(values, body);
  showLight();
  change('/api/settings', body);
}
const saveText = (key, value) => post('/api/settings', {[key]: value}, t('Saved')).then(r => { if (r) { settings = r; values = r.values; rev = r.rev; buildSettings(); } });

let status = null, settings = null, values = {}, effects = null, networks = null, films = null, rev = 0;

// ---- settings ----
// [section, key, label, kind, unit, step]
const FIELDS = [
  ['auto', 'timer', 'On and off by the clock', 'check'],
  ['auto', 'timerOn', 'On at', 'time'],
  ['auto', 'timerOff', 'Off at', 'time'],
  ['auto', 'rotate', 'Change the effects in turn', 'check'],
  ['auto', 'rotateS', 'Next effect every', 'number', 's', 5],
  ['auto', 'blendMs', 'Blending from one to the next', 'number', 'ms', 100],
  ['guess', 'windings', 'Windings round the tree', 'number'],
  ['string', 'leds', 'Number of LEDs', 'number'],
  ['string', 'order', 'Order of colours', 'orders'],
  ['string', 'pinLed', 'Data pin', 'ledPins'],
  ['string', 'supplyMa', 'Power supply', 'number', 'mA', 100],
];
const hhmm = m => String(Math.floor(m / 60)).padStart(2, '0') + ':' + String(m % 60).padStart(2, '0');
const minutesOf = text => { const m = /^(\d\d):(\d\d)/.exec(text); return m ? +m[1] * 60 + +m[2] : NaN; };

function row(parent, label, input, unit) {
  const el = document.createElement('label'), name = document.createElement('span'), holder = document.createElement('div');
  name.textContent = t(label);
  holder.className = 'ctl';
  holder.append(input);
  if (unit !== undefined) {
    const u = document.createElement('span');
    u.className = 'unit';
    u.textContent = unit;
    holder.append(u);
  }
  el.append(name, holder);
  parent.append(el);
  return el;
}

function buildSettings() {
  for (const section of new Set(FIELDS.map(f => f[0]))) $(section).textContent = '';
  for (const [section, key, label, kind, unit, step] of FIELDS) {
    let input;
    if (kind === 'orders' || kind === 'ledPins') {
      input = document.createElement('select');
      settings[kind].forEach((v, i) => input.add(kind === 'orders' ? new Option(v, i) : new Option('GPIO ' + v, v)));
    } else {
      input = document.createElement('input');
      input.type = kind === 'check' ? 'checkbox' : kind;
      if (kind === 'number') { [input.min, input.max] = settings.range[key]; if (step) input.step = step; }
    }
    if (kind === 'check') input.checked = values[key] !== 0; else input.value = kind === 'time' ? hhmm(values[key]) : values[key];
    input.onchange = () => {
      const v = kind === 'check' ? +input.checked : kind === 'time' ? minutesOf(input.value) : Math.round(input.value);
      if (Number.isFinite(v)) post('/api/settings', {[key]: v}, t('Saved')).then(r => { if (r) { settings = r; values = r.values; rev = r.rev; } buildSettings(); });
    };
    row($(section), label, input, unit && t(unit));
  }
  $('name').value = settings.name;
  $('zone').textContent = settings.timeZone;
  buildFavourites();
  showLight();
}

function buildFavourites() {
  if (!effects) return;
  $('favs').textContent = '';
  effects.effects.forEach((e, i) => {
    const el = document.createElement('label'), box = document.createElement('input');
    box.type = 'checkbox';
    box.checked = (values.favourites >> i) & 1;
    box.onchange = () => set({favourites: box.checked ? values.favourites | (1 << i) : values.favourites & ~(1 << i)});
    el.append(box, document.createTextNode(t(e.name)));
    $('favs').append(el);
  });
}

// ---- effects ----
const current = () => effects.effects[values.effect];

function buildEffects() {
  const list = $('effect');
  list.textContent = '';
  const groups = {};
  effects.effects.forEach((e, i) => {
    if (!groups[e.group]) { groups[e.group] = document.createElement('optgroup'); groups[e.group].label = t(e.group); list.append(groups[e.group]); }
    groups[e.group].append(new Option(t(e.name), i));
  });
  buildParams();
  buildFavourites();
}

const send = body => change('/api/effect', {effect: current().key, ...body});

function buildParams() {
  const e = current(), box = $('params');
  $('effect').value = values.effect;
  box.textContent = '';
  for (const p of e.params) {
    if (e.key === 'film' && p.key === 'film') { buildFilms(box, p); continue; }
    let input;
    const unit = p.unit === '/10' ? v => decimal(v / 10) : p.unit ? v => v + ' ' + p.unit : v => v;
    if (p.kind === 'choice' || p.kind === 'palette') {
      input = document.createElement('select');
      (p.kind === 'choice' ? p.options.split('|') : effects.palettes.map(q => q.name)).forEach((name, i) => input.add(new Option(t(name), i)));
    } else {
      input = document.createElement('input');
      input.type = p.kind;
      if (p.kind === 'range') { input.min = p.min; input.max = p.max; }
    }
    input.value = p.kind === 'color' ? '#' + p.value.toString(16).padStart(6, '0') : p.value;
    const el = row(box, p.name, input, p.kind === 'range' ? unit(p.value) : undefined);
    let swatch;
    const paint = () => { swatch.style.background = 'linear-gradient(90deg,' + effects.palettes[p.value].colors.match(/.{6}/g).map(c => '#' + c) + ')'; };
    if (p.kind === 'palette') { swatch = document.createElement('div'); swatch.className = 'swatch'; el.append(swatch); paint(); }
    input.oninput = () => {
      p.value = p.kind === 'color' ? parseInt(input.value.slice(1), 16) : +input.value;
      if (p.kind === 'range') el.querySelector('.unit').textContent = unit(p.value);
      if (swatch) paint();
      send({[p.key]: p.value});
    };
  }
  if (e.key === 'text') {
    const input = document.createElement('input');
    input.type = 'text';
    input.maxLength = 90;
    input.value = effects.text;
    input.oninput = () => { effects.text = input.value; send({text: input.value}); };
    row(box, 'Text', input);
  }
}

function chooseEffect(i) {
  values.effect = +i;
  values.on = 1;
  buildParams();
  showLight();
  send({});
}

function resetEffect() {
  for (const p of current().params) p.value = p.initial;
  buildParams();
  send({reset: 1});
}

// ---- own pictures ----
// The controller has a number of places for them, and shows an example for a place that is empty.
const thumbs = {};  // small pictures by the number the controller gives them
let adding = false;  // a picture is on its way
const taken = slot => films.films.some(f => f.slot === slot);
const free = () => [...Array(films.slots).keys()].find(slot => !taken(slot));

function buildFilms(parent, param) {
  const strip = document.createElement('div');
  strip.id = 'films';
  parent.append(strip);
  const add = (content, name, click, on) => {
    const b = document.createElement('button');
    b.append(content);
    b.title = b.ariaLabel = t(name);
    b.className = on ? 'on' : '';
    b.onclick = click;
    strip.append(b);
    return b;
  };
  for (const f of films.films) thumbnail(f, add('', 'Picture', () => chooseFilm(f.slot), f.slot === param.value));
  if (free() !== undefined) {
    add('\u26C4', 'Example', () => chooseFilm(free()), !taken(param.value));
    add(adding ? '\u2026' : '+', 'Add a picture', () => $('photo').click()).disabled = adding;
  }
  if (taken(param.value)) {
    const row = document.createElement('div'), b = document.createElement('button');
    row.className = 'row';
    b.className = 'plain';
    b.textContent = t('Delete this picture');
    b.onclick = () => deleteFilm(param.value);
    row.append(b);
    parent.append(row);
  }
  const hint = document.createElement('p');
  hint.className = 'dim';
  hint.textContent = t('Simple subjects on an even background look best; of an animation only the first picture is taken. The app can also draw and animate.');
  parent.append(hint);
}

async function thumbnail(film, button) {
  try {
    thumbs[film.id] ??= drawFilm(await (await fetch('/api/film?slot=' + film.slot, {cache: 'no-store'})).arrayBuffer()).toDataURL();
    const picture = new Image();  // each place has its own, even if two hold the same film
    picture.src = thumbs[film.id];
    button.append(picture);
  } catch (e) {}  // the button stays empty but can be pressed
}

// The first picture of a film file, see tree/film.h.
function drawFilm(file) {
  const view = new DataView(file), c = document.createElement('canvas'), pixels = c.getContext('2d');
  const colors = 16, points = colors + 3 * view.getUint8(7) + 2 * view.getUint16(8, true);
  c.width = view.getUint8(5);
  c.height = view.getUint8(6);
  for (let i = 0; i < c.width * c.height; i++) {
    const n = view.getUint8(points + i), eye = k => 255 * Math.pow(view.getUint8(colors + 3 * n - 3 + k) / 255, .45) | 0;
    if (n) { pixels.fillStyle = `rgb(${eye(0)},${eye(1)},${eye(2)})`; pixels.fillRect(i % c.width, i / c.width | 0, 1, 1); }
  }
  return c;
}

function chooseFilm(slot) {
  const e = current();
  if (e.key !== 'film') return;  // another effect has been chosen meanwhile
  e.params.find(p => p.key === 'film').value = slot;
  send({film: slot});
  buildParams();
}

async function addFilm(input) {
  const photo = input.files[0], slot = free();
  input.value = '';  // so that the same photo can be chosen again
  if (!photo || adding || slot === undefined) return;
  adding = true;
  buildParams();
  try {
    const file = filmFile(filmPoints(await smallPicture(photo))), id = new DataView(file.buffer).getUint32(12, true), data = new FormData();
    data.append('film', new Blob([file]));
    await call('/api/film?slot=' + slot, data);
    films.films = [...films.films.filter(f => f.slot !== slot), {slot, id}].sort((a, b) => a.slot - b.slot);
    thumbs[id] = drawFilm(file.buffer).toDataURL();
    toast(t('Saved'));
  } catch (e) { toast(e.message, true); }
  adding = false;
  if (taken(slot)) chooseFilm(slot); else buildParams();
}

async function deleteFilm(slot) {
  if (!confirm(t('Delete this picture?'))) return;
  try {
    await call('/api/film?slot=' + slot, undefined, 'DELETE');
    films.films = films.films.filter(f => f.slot !== slot);
    toast(t('Saved'));
  } catch (e) { toast(e.message, true); }
  buildParams();
}

// The picture with at most 96 pixels along its longer side. Large steps would leave out pixels.
async function smallPicture(file) {
  const image = new Image();
  image.src = URL.createObjectURL(file);
  try { await image.decode(); } catch (e) { throw new Error(t('This file cannot be read as a picture.')); }
  let from = image, w = image.naturalWidth, h = image.naturalHeight;
  do {
    const step = Math.max(.5, Math.min(1, 96 / Math.max(w, h))), c = document.createElement('canvas');
    c.width = w = Math.max(1, Math.round(w * step));
    c.height = h = Math.max(1, Math.round(h * step));
    c.getContext('2d').drawImage(from, 0, 0, w, h);
    from = c;
  } while (Math.max(w, h) > 96);
  URL.revokeObjectURL(image.src);
  return from.getContext('2d').getImageData(0, 0, w, h);
}

// Makes 16 points along the longer side out of it, as amounts of light. What the tree can show is
// coarse, so an even background is left out and the subject made as large and bright as possible.
// The app does the same, see FilmMaker.
function filmPoints({data, width: w, height: h}) {
  const SIDE = 16, at = (x, y) => 4 * (y * w + x), border = [];
  let empty = 0;
  for (let i = 3; i < data.length; i += 4) empty += data[i] < 128;
  for (let x = 0; x < w; x++) border.push(at(x, 0), at(x, h - 1));
  for (let y = 0; y < h; y++) border.push(at(0, y), at(w - 1, y));
  if (empty <= w * h / 50) {
    const middleOf = pixels => [0, 1, 2].map(k => pixels.map(i => data[i + k]).sort((a, b) => a - b)[pixels.length >> 1]);
    let middle = middleOf(border);
    const off = i => Math.max(...middle.map((m, k) => Math.abs(data[i + k] - m)));
    const even = border.filter(i => off(i) < 26);
    // The rest of the border may belong to a subject that touches it.
    if (even.length >= .6 * border.length) {
      middle = middleOf(even);
      const usual = even.map(off).sort((a, b) => a - b)[Math.floor(.85 * (even.length - 1))];
      // The more even the border, the less may the background differ: a white beard on white
      // paper is only told apart by its faint edge. Pixels at the edge are partly background.
      const open = border, same = Math.min(26, Math.max(8, 3 * usual)), edge = [];
      while (open.length) {
        const i = open.pop(), x = i / 4 % w, y = i / 4 / w | 0;
        if (!data[i + 3]) continue;
        if (off(i) >= same) { if (off(i) < 100) edge.push(i); continue; }
        data[i + 3] = 0;
        empty++;
        if (x > 0) open.push(i - 4);
        if (x < w - 1) open.push(i + 4);
        if (y > 0) open.push(i - 4 * w);
        if (y < h - 1) open.push(i + 4 * w);
      }
      for (const i of edge) data[i + 3] = 0;
    }
  }
  // the subject, or the square in the middle of a picture without a background
  let left = w, top = h, right = 0, bottom = 0;
  if (empty <= w * h / 50) {
    const side = Math.min(w, h);
    [left, top] = [(w - side) / 2, (h - side) / 2];
    [right, bottom] = [left + side, top + side];
  } else {
    for (let y = 0; y < h; y++) for (let x = 0; x < w; x++) if (data[at(x, y) + 3] > 127) {
      [left, top, right, bottom] = [Math.min(left, x), Math.min(top, y), Math.max(right, x + 1), Math.max(bottom, y + 1)];
    }
  }
  if (right <= left) throw new Error(t('The picture is empty.'));
  const cell = Math.max(right - left, bottom - top) / SIDE, count = length => Math.max(1, Math.ceil(length / cell - .25));
  const width = count(right - left), height = count(bottom - top);
  left += (right - left - width * cell) / 2;
  top += (bottom - top - height * cell) / 2;

  const light = v => Math.pow(v / 255, 2.2), cells = [];
  for (let n = 0; n < width * height; n++) {
    let sum = [0, 0, 0], opaque = 0;
    for (let s = 0; s < 64; s++) {
      const x = Math.floor(left + (n % width + (s % 8 + .5) / 8) * cell), y = Math.floor(top + ((n / width | 0) + ((s >> 3) + .5) / 8) * cell);
      if (x < 0 || y < 0 || x >= w || y >= h || data[at(x, y) + 3] < 128) continue;
      sum = sum.map((v, k) => v + light(data[at(x, y) + k]));
      opaque++;
    }
    cells.push({opaque, light: sum.map(v => v / opaque)});
  }
  // Points that are at least half covered; fewer will do for a drawing of thin lines.
  let least = 64, points;
  do { least /= 2; points = cells.map(c => c.opaque >= least ? c.light : null); } while (least > 4 && points.filter(p => p).length < cells.length / 8);
  if (!points.some(p => p)) throw new Error(t('The picture is empty.'));
  const brightest = points.filter(p => p).map(p => Math.max(...p)).sort((a, b) => a - b), gain = Math.min(6, Math.max(1, 1 / brightest[Math.floor(.97 * (brightest.length - 1))]));
  return {width, height, points: points.map(p => {
    if (!p) return null;
    const grey = gain * (.2126 * p[0] + .7152 * p[1] + .0722 * p[2]);
    return p.map(v => Math.min(1, Math.max(0, grey + 1.35 * (gain * v - grey))));
  })};
}

function filmFile({width, height, points}) {
  // As many shades as go into 255 colours; the steps are smaller where it is dark, as for the eye.
  let colors, shades = 128;
  const color = p => p.map(v => Math.round(255 * (Math.round(Math.sqrt(v) * shades) / shades) ** 2)).join();
  do { shades /= 2; colors = [...new Set(points.filter(p => p).map(color))]; } while (colors.length > 255);
  const start = 16 + 3 * colors.length + 2, file = new Uint8Array(start + points.length), view = new DataView(file.buffer);
  file.set([76, 70, 76, 77, 1, width, height, colors.length]);  // "LFLM", version
  view.setUint16(8, 1, true);  // one picture...
  file.set(colors.join().split(',').map(Number), 16);
  view.setUint16(start - 2, 1000, true);  // ... of one second
  points.forEach((p, i) => file[start + i] = p ? colors.indexOf(color(p)) + 1 : 0);
  let crc = ~0;
  file.forEach((v, i) => {
    if (i >= 12 && i < 16) return;
    crc ^= v;
    for (let k = 0; k < 8; k++) crc = crc >>> 1 ^ (crc & 1 && 0xEDB88320);
  });
  view.setUint32(12, ~crc, true);
  return file;
}

// ---- the picture ----
// The colours the LEDs show right now, drawn at the place of each LED.
let live = true, spots = null, spotsKey = '';

// The same guess the controller makes without a scan, see tree/led_map.cpp.
function guessSpots(n, windings) {
  const r0 = .3, r1 = .02, slope = r0 - r1;
  return Array.from({length: n}, (_, i) => {
    const h = (r0 - Math.sqrt(Math.max(0, r0 * r0 - slope * (n > 1 ? i / (n - 1) : 0) * (r0 + r1)))) / slope;
    const a = 2 * Math.PI * windings * h, r = r0 - slope * h;
    return [r * Math.sin(a), h, r * Math.cos(a)];
  });
}

async function loadSpots() {
  const key = status.layoutId + '/' + status.leds + '/' + values.windings;
  if (key === spotsKey) return;
  spotsKey = key;
  spots = guessSpots(status.leds, values.windings || 10);
  if (!status.layoutId) return;
  try {
    const view = new DataView(await (await fetch('/api/layout', {cache: 'no-store'})).arrayBuffer());
    const n = Math.min(view.getUint16(6, true), status.leds), at = i => o => view.getInt16(32 + i * 8 + o, true) / 16384;
    spots = Array.from({length: n}, (_, i) => view.getUint8(39 + i * 8) & 12 ? [0, -9, 0] : [at(i)(0), at(i)(2), at(i)(4)]);
  } catch (e) { spotsKey = ''; }
}

async function drawTree() {
  let wait = 1000;
  if (live && status && spots && !document.hidden) {
    try {
      const rgb = new Uint8Array(await (await fetch('/api/live', {cache: 'no-store'})).arrayBuffer());
      const c = $('tree').getContext('2d');
      // LED values are amounts of light; a screen wants them bent to the eye. The brightness
      // setting is taken out, so the picture stays clear on a dim tree.
      const gain = status.showing === 'none' ? 100 / values.brightness : 2;
      const eye = v => Math.min(255, 255 * Math.pow(Math.min(1, v / 255 * gain), .45)) | 0;
      c.fillStyle = '#0d1216';
      c.fillRect(0, 0, 600, 600);
      const order = spots.map((_, i) => i).sort((a, b) => spots[a][2] - spots[b][2]);
      for (const i of order) {
        const [x, y, z] = spots[i], near = .75 + z * .8;
        c.fillStyle = `rgb(${eye(rgb[i * 3])},${eye(rgb[i * 3 + 1])},${eye(rgb[i * 3 + 2])})`;
        c.globalAlpha = Math.max(.25, Math.min(1, near));
        c.beginPath();
        c.arc(300 + x * 560, 580 - y * 560, 5.5 * near + 1, 0, 7);
        c.fill();
      }
      c.globalAlpha = 1;
      wait = 200;
    } catch (e) {}
  }
  setTimeout(drawTree, wait);
}

// ---- status ----
const STARTS = {power: 'power-up', restart: 'a restart', crash: 'a crash', watchdog: 'a hang', brownout: 'a drop in the supply voltage'};

function showLight() {
  $('power').className = values.on ? 'on' : '';
  if (document.activeElement !== $('brightness')) $('brightness').value = values.brightness;
  $('brightnessUnit').textContent = values.brightness + ' %';
  if (effects) $('state').textContent = !values.on ? t('Off') : t(current().name);
}

let trying = '';  // the network somebody has just entered
let choosing = false;  // connected, but another network is wanted
function showWifi(w) {
  const problems = {wrong_password: 'The password was not right.', not_found: 'This network was not found. Is the name right, and is it a 2.4 GHz network?',
    no_address: 'The router gave no address. Try once more, or restart the router.', failed: 'The router refused the connection.'};
  const el = $('wifiState');
  let text = '';
  el.className = '';
  if (trying && w.attempt === 'connecting') text = t('Trying to join “{0}”…', trying);
  else if (trying && problems[w.attempt]) { text = t(problems[w.attempt]); el.className = 'bad'; }
  else if (trying && w.state === 'connected') text = t('It works. The tree is now at {0}. Connect this phone to your home network again and open that address, or use the app.', 'http://' + w.ip);
  else if (w.state === 'connected') text = t('Connected to “{0}”, signal {1} dBm', w.name, w.rssi) + '. ' + t('Address: http://{0} or http://{1}.local', w.ip, status.host);
  else if (values.alone) text = t('Used without home Wi-Fi.');
  else if (w.name) text = t('Looking for “{0}”…', w.name);
  else text = t('Choose your home network. The tree then works with the app and this page from everywhere in the house.');
  el.textContent = text;
  $('wifiJoin').disabled = w.attempt === 'connecting';
  $('wifi').className = !w.name && !values.alone ? 'first' : '';
  $('alone').hidden = !!w.name || !!values.alone;
  $('forget').hidden = !w.name;
  $('wifiForm').hidden = w.state === 'connected' && !trying && !choosing;
  $('another').hidden = !$('wifiForm').hidden;
  if (ownPassword) $('own').textContent = t('The controller’s own network: “{0}”, password {1}. It opens by itself when the home network is gone for some minutes, and for ten minutes when the BOOT button is held for three seconds.', w.ownName, ownPassword);
}

function showStatus(s) {
  const first = !status;
  status = s;
  $('title').textContent = document.title = s.name;
  $('sub').textContent = s.clockSet ? new Date(s.time * 1000).toLocaleString(locale(), {dateStyle: 'medium', timeStyle: 'short'}) : s.host;
  showLight();
  if (s.showing !== 'none') $('state').textContent = t({scan: 'Scan in progress', drawing: 'A picture is being drawn'}[s.showing] || 'Test picture');
  const notes = [t('About {0} A of {1} A', decimal(s.mA / 1000), decimal(s.limitMa / 1000)) + (s.limited ? t(', dimmed to stay within the power supply') : '') + '.'];
  if (effects && current().dims > s.layoutDims) notes.push(t('This effect needs the positions of the LEDs. Scan the tree with the app.'));
  if (s.timerWaiting) notes.push(t('The timer waits for the time.'));
  $('needs').textContent = notes.join(' ');
  $('layout').textContent = t(!s.layoutId ? 'The tree has not been scanned yet. The positions are guessed from the order on the string: effects from bottom to top work, turning ones only roughly.' :
    s.layoutDims === 3 ? 'Scanned from several sides.' : 'Scanned from the front. Height and side are measured, the depth is an estimate.');
  $('guess').hidden = !!s.layoutId;
  showWifi(s.wifi);
  $('sys').textContent = t('Version {0}, running for {1} h {2} min, last started by {3}. {4} pictures per second. Free memory {5} kB.',
    s.version, Math.floor(s.uptime / 3600), Math.floor(s.uptime % 3600 / 60), t(STARTS[s.start] || 'something unknown'), s.fps, Math.round(s.heap / 1024));
  if (settings) loadSpots();
  if (!ownPassword) learnOwnPassword();
  if (!s.clockSet) call('/api/time', {utc: Math.floor(Date.now() / 1000)}).catch(() => {});
  if (first && s.wifi.state !== 'connected') search(true);
  // Somebody else has changed something: the app, the timer, another page.
  if (s.rev !== rev && !busy) loadAll();
}

function refresh() {
  call('/api/status').then(showStatus).catch(() => $('state').textContent = t('No answer from the controller…'))
    .finally(() => setTimeout(refresh, document.hidden ? 5000 : 1000));
}

let loading = false;
async function loadAll() {
  if (loading) return;
  loading = true;
  try {
    settings = await call('/api/settings');
    values = settings.values;
    effects = await call('/api/effects');
    films = await call('/api/films');
    rev = settings.rev;  // only now: as long as anything is missing, refresh() asks again
    const typing = document.activeElement && ['INPUT', 'SELECT'].includes(document.activeElement.tagName) && document.activeElement.type !== 'range';
    if (!typing) { buildSettings(); buildEffects(); }
  } catch (e) { toast(e.message, true); }
  loading = false;
}

// ---- Wi-Fi ----
let ownPassword = '';
const learnOwnPassword = () => call('/api/wifi').then(w => { ownPassword = w.ownPassword; }).catch(() => {});

function listNetworks() {
  const list = $('wifiList');
  list.textContent = '';
  list.add(new Option(t(networks.searching && !networks.networks.length ? 'Searching…' : networks.networks.length ? 'Choose a network' : 'None found'), ''));
  for (const n of networks.networks) list.add(new Option(n.name + ' (' + n.rssi + ' ' + t('dBm') + ')', n.name));
  if (networks.networks.some(n => n.name === $('wifiName').value)) list.value = $('wifiName').value;
}

function search(first) {
  const poll = again => call('/api/networks' + (again ? '?search=1' : '')).then(r => {
    networks = r;
    listNetworks();
    if (r.searching) setTimeout(poll, 1000);
    else if (first && !r.networks.length) search();
  }).catch(() => setTimeout(poll, 2000));
  poll(!first);
}

function joinWifi() {
  const name = $('wifiName').value, password = $('wifiPass').value;
  if (!name) return toast(t('Enter the network name'), true);
  if (password.length > 0 && password.length < 8) return toast(t('A Wi-Fi password has at least 8 characters'), true);
  post('/api/wifi', {name, password}).then(r => {
    if (!r) return;
    trying = name;
    status.wifi.attempt = 'connecting';
    showWifi(status.wifi);
    // The first time the clock of the tree gets the time zone of the phone as well.
    if (!status.wifi.name) call('/api/settings', {timeZone: zoneRule()}).catch(() => {});
  });
}

function anotherWifi() { choosing = true; showWifi(status.wifi); search(); }

function setAlone() {
  if (ownPassword && !confirm(t('The controller’s network now needs the password {0}. Write it down before you continue.', ownPassword))) return;
  post('/api/settings', {alone: 1}, t('Saved'));
}

function forgetWifi() { if (confirm(t('Forget the home network?'))) post('/api/reset', {what: 'wifi'}, t('Saved')); }

// ---- the rest ----
function show(what) { post('/api/show', {what}); }
function restart() { post('/api/restart', {}, t('Restarting…')); }
function forgetAll() { if (confirm(t('Settings, Wi-Fi, the scan of the tree and your pictures will be erased. Continue?'))) post('/api/reset', {what: 'all'}, t('Restarting…')); }

function update() {
  const file = $('fw').files[0];
  if (!file) return toast(t('Choose the firmware file first'), true);
  const data = new FormData();
  data.append('firmware', file);
  const request = new XMLHttpRequest();
  request.open('POST', '/update');
  request.setRequestHeader('X-Requested-With', 'luminance');
  request.upload.onprogress = e => toast(t('Uploading {0} %', Math.round(100 * e.loaded / e.total)));
  request.onload = () => request.status === 200 ? toast(t('Installed. Restarting…')) : toast(t(request.responseText) || t('Update failed'), true);
  request.onerror = () => toast(t('Upload failed'), true);
  request.send(data);
}

// The time zone of this device as the controller wants it: a POSIX rule such as
// <+02>-2<+03>,M3.5.0/3,M10.5.0/4, worked out from the days this year on which its clock changes.
function zoneRule() {
  const year = new Date().getFullYear(), east = d => -d.getTimezoneOffset(), two = n => String(n).padStart(2, '0');
  const name = m => '<' + (m < 0 ? '-' : '+') + two(Math.floor(Math.abs(m) / 60)) + (m % 60 ? two(Math.abs(m) % 60) : '') + '>';
  const hours = m => (m < 0 ? '-' : '') + Math.floor(Math.abs(m) / 60) + (m % 60 ? ':' + two(Math.abs(m) % 60) : '');
  const changes = [];
  for (let d = 0; d < 366; d++) {
    let from = new Date(year, 0, 1 + d), to = new Date(year, 0, 2 + d);
    if (from.getFullYear() !== year || east(from) === east(to)) continue;
    const before = east(from);
    while (to - from > 1000) { const mid = new Date((+from + +to) / 2); if (east(mid) === before) from = mid; else to = mid; }
    // The rule gives the local time before the change.
    const at = new Date(Math.round(+to / 60000) * 60000 + before * 60000);
    const day = at.getUTCDate(), days = new Date(Date.UTC(year, at.getUTCMonth() + 1, 0)).getUTCDate();
    changes.push({summer: east(to) > before, rule: 'M' + (at.getUTCMonth() + 1) + '.' + (day + 7 > days ? 5 : Math.ceil(day / 7)) + '.' + at.getUTCDay() + '/' + hours(at.getUTCHours() * 60 + at.getUTCMinutes())});
  }
  const offsets = [east(new Date(year, 0, 1)), east(new Date(year, 6, 1))], winter = Math.min(...offsets), summer = Math.max(...offsets);
  if (changes.length !== 2 || winter === summer) return name(offsets[0]) + hours(-offsets[0]);
  const start = changes.find(c => c.summer), end = changes.find(c => !c.summer);
  return name(winter) + hours(-winter) + name(summer) + (summer - winter === 60 ? '' : hours(-summer)) + ',' + start.rule + ',' + end.rule;
}

setLanguage(lang);
loadAll().then(refresh);
drawTree();
</script>
</body>
</html>
)HTML";
