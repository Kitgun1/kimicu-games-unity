# Переход с Playgama Bridge на Kimicu в Unity WebGL

Цель перехода — оставить в Unity один набор вызовов C# и выпускать две сборки. На Kimicu Games игра работает с SDK портала. Для Playgama кабинет создаёт отдельный ZIP с адаптером к официальному Bridge v2. Одна и та же игра на двух площадках имеет **разные аккаунты, сохранения, статистику и сетевые комнаты**.

Сопоставление приведено для `com.playgama.bridge` 2.5.0 и [пакета Kimicu Games для Unity](https://games.kimicu.online/docs/unity) `online.kimicu.games` версии `1.0.0`. [Краткая инструкция на сайте](https://games.kimicu.online/docs/migration). Если игра уже опубликована, сначала проверь [перенос сохранений](#перенос-сохранений). До обновления пригодятся предыдущий ZIP, старый файл конфигурации Playgama и перечень ключей прогресса.

## Подключение через Unity Package Manager

Для версии `1.0.0` используй следующий адрес пакета. Суффикс закрепляет версию при установке.

```text
https://github.com/Kitgun1/kimicu-games-unity.git#v1.0.0
```

1. Если раньше копировал файлы вручную, перед установкой удали из проекта старый глобальный `Assets/Kimicu.cs` и `Assets/Plugins/WebGL/Kimicu.jslib`. При наличии своих правок предварительно сохрани их отдельно. У пакета есть собственные C# и WebGL-плагины.
2. Открой **Window → Package Management → Package Manager → + → Install package from git URL**, вставь адрес и нажми **Install**. Название пункта зависит от версии редактора. [Установка пакета по Git URL в Unity](https://docs.unity3d.com/6000.0/Documentation/Manual/upm-ui-giturl.html).
3. В файлах C# подключи `using Kimicu.Games;`. Для своей сборки с `.asmdef` добавь ссылку на `Kimicu.Games`. Старые C# вызовы `Kimicu.` переименуй в `KimicuSdk.`. В HTML и JavaScript имя `Kimicu` сохраняется.
4. Найди вызовы `Bridge.`, директивы `using Playgama`, обработчики событий и ссылки на старую сборку в `.asmdef`. Перенеси их по таблицам ниже. Убери зависимость от старого пакета через Package Manager, когда его API больше нигде не требуется. Для платежей, авторизации и таблиц лидеров продумай отдельный путь до удаления зависимости.
5. [Автоматическое подключение](https://games.kimicu.online/docs/unity) включено по умолчанию в **Tools → Kimicu Games → Integrate SDK in WebGL Builds**. Выбери обычный веб-шаблон Unity и собери WebGL в пустую папку. Проверь итоговый `index.html`. Первым обычным скриптом в `<head>` должен идти `<script src="/kimicu.js"></script>`. Загрузчик Unity должен запускаться один раз после завершения `Kimicu.init()`. Если Unity предупреждает о нестандартном шаблоне, перед загрузкой движка в собственном асинхронном загрузчике дождись `await window.__kimicuUnity.initialized`.
6. [Загрузи исходный ZIP на Kimicu](https://games.kimicu.online/docs/publish). Для этой сборки исключи старый загрузчик Playgama, `playgama-bridge-config.json` и `kimicu-playgama.js`. [Экспорт из кабинета](https://games.kimicu.online/docs/playgama) добавит их в копию для Playgama.

Шаблон самого Playgama Bridge уже выполняет свою инициализацию. При переходе оставь один путь загрузки SDK, иначе браузер может запустить два загрузчика или отправить два сигнала готовности. [Шаблон Playgama Unity](https://wiki.playgama.com/playgama/bridge-sdk/setup).

## Запуск, звук и пауза

В этом руководстве `s` — результат `var s = await KimicuSdk.InitAsync()`. Вызывай методы из главного потока Unity. В редакторе и вне WebGL `KimicuSdk.IsAvailable` возвращает `false`. В браузере это свойство проверяет наличие адаптера. Успешный запуск подтверждает завершение `InitAsync()`.

| В Playgama Unity | В Kimicu | Когда вызывать |
| --- | --- | --- |
| Автозапуск Bridge в веб-шаблоне | `await KimicuSdk.InitAsync()` | В загрузчике C# для получения сессии после инициализации в HTML |
| `Bridge.platform.language` | `s.language` | Перед выбором локали и показом первого текста |
| `Bridge.player.name`, `Bridge.player.isGuest` | `s.player.name`, `s.player.guest` | Для отображения текущего игрока |
| `Bridge.platform.isAudioEnabled` | `s.sound` и `s.paused` | До начала воспроизведения звука |
| `Bridge.platform.audioStateChanged` | `KimicuSdk.SoundChanged` | Обработчик принимает `bool sound` |
| `Bridge.platform.pauseStateChanged` | `KimicuSdk.VisibilityChanged` | Обработчик принимает `bool paused, bool sound` |
| Загрузка движка и ресурсов | `await KimicuSdk.ProgressAsync(percent)` | От 0 до 100 для этапов загрузки, которыми управляет C# |
| `Bridge.platform.SendMessage(PlatformMessage.GameReady)` | `await KimicuSdk.ReadyAsync()` | Один раз на первом кадре, когда игрок уже может управлять меню или игрой |

Фрагмент ниже возвращает исходный JSON вызывающему коду. Положи метод внутрь своего класса загрузчика, а директивы `using` в начало файла. Вызови `ReadyAsync()` отдельно после применения языка, звука, паузы и сохранения.

```csharp
using System;
using System.Threading.Tasks;
using Kimicu.Games;

static async Task<string> ReadInitialStateAsync()
{
    if (!KimicuSdk.IsAvailable)
        throw new PlatformNotSupportedException("Требуется WebGL с адаптером Kimicu.");

    await KimicuSdk.InitAsync();
    return await KimicuSdk.LoadAsync();
}
```

До начала чтения данных подпишись на оба события. После `InitAsync()` прочитай `KimicuSdk.Current.paused` и `KimicuSdk.Current.sound`. Обработчики обновляют состояние даже во время загрузки. Учитывай отдельно паузу игрока и паузу площадки. Управление и звук можно вернуть, когда обе причины паузы сняты. Звук дополнительно зависит от настройки игрока и разрешения площадки. Обязательно снимай подписки через `-=` при уничтожении объекта. `KimicuSdk.Shutdown()` отменяет незавершённые запросы и снимает все подписки при окончательном закрытии приложения.

`s.platform` принимает `"kimicu"` или `"playgama"` и указывает, какой адаптер работает. Исходный `Bridge.platform.id` мог содержать имя конкретной площадки дистрибуции. Проверяй доступные функции через `s.ads` и `s.rooms`. [Требования Playgama к запуску](https://wiki.playgama.com/playgama/bridge-sdk/api#required-steps) и [события платформы](https://wiki.playgama.com/playgama/bridge-sdk/api/platform).

## Перенос сохранений

`Bridge.storage` позволяет оперировать набором ключей. Kimicu принимает **один JSON-документ** на игру. Рекорд хранится отдельно. Объедини нужные поля в сериализуемый объект и добавь в него номер схемы. Сохраняй документ целиком после значимого изменения.

| В Playgama Unity | В Kimicu |
| --- | --- |
| `Bridge.storage.Get(keys, callback)` | `string json = await KimicuSdk.LoadAsync()`. Отсутствие прогресса даёт `null` |
| `Bridge.storage.Set(data, callback)` | `await KimicuSdk.SaveAsync(JsonUtility.ToJson(data))` для объекта с сериализуемыми полями |
| `Bridge.storage.Delete(keys, callback)` | Для удаления поля запиши обновлённый документ. `await KimicuSdk.SaveAsync(null)` очищает весь прогресс, сохраняя рекорд |

Передавай ровно один слой JSON. Если есть готовая строка JSON, передай её прямо в `SaveAsync`. Для `JsonUtility` подходит класс с `[Serializable]` и открытыми полями. Старый `Dictionary<string, object>` сначала преобразуй в типизированный объект. Лимит документа в адаптере составляет 32 КиБ в UTF-8. На Kimicu действуют 45 попыток записи в минуту для одной запущенной сборки. [Сериализация в Unity](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/JsonUtility.ToJson.html).

[Адаптер Playgama](https://games.kimicu.online/kimicu-playgama.js) при инициализации запрашивает через Bridge два ключа за один вызов. В `kimicu_save_v1` ожидается сериализованный документ, в `kimicu_best_v1` — десятичная строка с целым рекордом от 0 до 1 000 000 000. Для прежних ключей есть отдельный способ чтения.

### Если игра уже опубликована на Playgama

`await KimicuSdk.ReadPlaygamaAsync("save_v1")` читает **одно исходное значение** из основного хранилища Bridge той же игры на Playgama. Вызов возвращает `Task<string>`. При отсутствии ключа или запуске на Kimicu результат равен `null`. Ошибка чтения на Playgama вызывает исключение. Заменяй `"save_v1"` фактическим именем старого ключа.

1. В первую очередь вызови `LoadAsync()`. Если документ существует, проверь его формат и используй его. При ошибке или незнакомой версии останови автосохранение. Нельзя молча откатить новый прогресс к старому.
2. Если нового документа нет, проверь площадку и запроси прежний ключ. При нескольких ключах собери все необходимые значения до записи. Проверь обязательные поля, версию, типы и диапазоны.
3. Преобразуй документ, проверь результат, дождись `SaveAsync`. Сохрани прежние ключи. При ошибке оставь возможность повторить импорт. Это работает и для тех, кто пропустил промежуточный выпуск.
4. На следующем запуске убедись, что новое сохранение загружается раньше старого. Для намеренного сброса запиши валидный документ новой схемы с начальными значениями или признаком сброса. После `SaveAsync(null)` прежний ключ может снова импортироваться.

Пример метода для загрузчика с `using System;`, `using System.Threading.Tasks;` и `using Kimicu.Games;`. Функции проверки и преобразования передаёт твой код, которому известен формат данных. Исключения обрабатывай на экране загрузки.

```csharp
static async Task<string> LoadOrImportAsync(
    Func<string, bool> validCurrent,
    Func<string, bool> validLegacy,
    Func<string, string> convertLegacy)
{
    var current = await KimicuSdk.LoadAsync();
    if (current != null)
    {
        if (!validCurrent(current))
            throw new FormatException("Неизвестный формат сохранения.");
        return current;
    }

    if (KimicuSdk.Current.platform != "playgama") return null;
    var legacy = await KimicuSdk.ReadPlaygamaAsync("save_v1");
    if (legacy == null) return null;
    if (!validLegacy(legacy))
        throw new FormatException("Не удалось проверить прежнее сохранение.");

    var converted = convertLegacy(legacy);
    if (string.IsNullOrWhiteSpace(converted) || !validCurrent(converted))
        throw new FormatException("Не удалось преобразовать сохранение.");

    await KimicuSdk.SaveAsync(converted);
    return converted;
}
```

Вызывай этот метод **вместо** простого чтения после `InitAsync()`. Преобразование должно давать полный JSON-документ. Импорт старого рекорда в собственное поле прогресса не обновляет `s.best`. Отдельной команды прямой записи рекорда в SDK нет.

Чтение прежних ключей работает только в пределах исходной игры и её хранилища Playgama. Оно не связывает аккаунты с Kimicu. На Kimicu гость хранит прогресс в браузере, вошедший игрок — в своей библиотеке на сервере. Предпросмотр использует временную память.

При ошибке чтения, неизвестной версии документа или таймауте останови автосохранение и предложи повторную загрузку. Только успешный ответ `null` означает отсутствие документа в текущем формате. Дожидайся записи перед следующей операцией. На Playgama после инициализации `LoadAsync()` читает локальную копию адаптера. Для проверки реальной записи заново открой страницу. В сборке Playgama используй Bridge Storage для всех данных игрока, включая настройки. [Правила хранения Playgama](https://wiki.playgama.com/playgama/bridge-sdk/api/storage).

## Раунды, уровни и аналитика

В `com.playgama.bridge` 2.5.0 значения `PlatformMessage.GameplayStarted` и `GameplayStopped` помечены как устаревшие. Определи, что означал каждый вызов. Старт попытки, достижение уровня и сворачивание вкладки требуют разных действий.

| Игровое событие | Метод Kimicu | Что получает Playgama |
| --- | --- | --- |
| Началась попытка | `await KimicuSdk.StartAsync()` | Событие аналитики `round_started` |
| Попытка завершена | `bool finished = await KimicuSdk.FinishAsync(score)` | `round_finished` и обновление личного рекорда при улучшении |
| `PlatformMessage.LevelStarted` | `await KimicuSdk.LevelAsync("start", level)` | `level_started` |
| `PlatformMessage.LevelCompleted` | `await KimicuSdk.LevelAsync("complete", level, score)` | `level_completed` и отдельное `level_value` для переданного числа |
| `PlatformMessage.LevelFailed` | `await KimicuSdk.LevelAsync("fail", level)` | `level_failed` |
| `Bridge.analytics.Send(...)` | `await KimicuSdk.EventAsync("tutorial_step", value: 2, level: 1)` | Пользовательское событие с числовыми полями |

- `StartAsync` вызывай при начале игры после `ReadyAsync`. Повторный старт до завершения не открывает ещё один раунд. При обычной паузе не завершай попытку. Для сообщений `LevelPaused` и `LevelResumed` в общем API нет прямых вызовов.
- `FinishAsync` принимает целое число от 0 до 1 000 000 000, по умолчанию 0. Вне раунда он вернёт `false`. Раунд закрывается до окончания записи рекорда. При ошибке записи повторный `FinishAsync` уже не закроет тот же раунд. Прогресс записывай отдельно. `s.best` показывает рекорд при запуске.
- `LevelAsync(step, level, value?)` и `EventAsync(name, value?, level?)` возвращают `Task<bool>`. Обрати внимание на **разный порядок аргументов**. `false` означает, что событие не было принято. Не блокируй прохождение при отказе аналитики. Успешный ответ SDK сам по себе не подтверждает попадание в отчёт.
- Допустимы уровни от 1 до 1 000 000 и конечные значения от −1 000 000 000 до 1 000 000 000. Имя события начинается со строчной латинской буквы, содержит от 2 до 40 строчных латинских букв, цифр или подчёркиваний. Действует фильтр персональных данных и длинных идентификаторов. Произвольный словарь, строки и булевы параметры из `Bridge.analytics.Send` нужно заранее свести к именованным событиям и двум числам.
- В Playgama адаптер сам отправляет сообщения уровня через Bridge. Дополнительный `EventAsync("level_completed")` задвоит событие. [Аналитика Playgama](https://wiki.playgama.com/playgama/bridge-sdk/api/analytics).

## Реклама и награда

| В Playgama Unity | В Kimicu |
| --- | --- |
| `Bridge.advertisement.isInterstitialSupported` | `s.ads.interstitial` |
| `Bridge.advertisement.isRewardedSupported` | `s.ads.rewarded` |
| `Bridge.advertisement.ShowInterstitial(placement)` | `await KimicuSdk.InterstitialAsync(placement)` |
| `Bridge.advertisement.ShowRewarded(placement)` и `rewardedStateChanged` | `var result = await KimicuSdk.RewardedAsync(placement)` и проверка `result.rewarded` |

Показывай полноэкранную рекламу в естественном перерыве, когда игра уже готова. Частоту контролирует площадка. На Kimicu имя места показа необязательно, допустимы 1–48 латинских букв, цифры, дефис и подчёркивание. В предпросмотре и у администраторов Kimicu внешняя реклама отключена.

Спрячь кнопку вознаграждения при `!s.ads.rewarded`. Вызывай метод по явному нажатию и блокируй повторное нажатие до завершения запроса. Этот фрагмент использует те же директивы `using`, что и пример загрузки. Метод возвращает разрешение выдать одну награду.

```csharp
static async Task<bool> RequestRewardAsync()
{
    if (!KimicuSdk.Current.ads.rewarded) return false;
    var result = await KimicuSdk.RewardedAsync("bonus");
    return result.rewarded;
}
```

`status` принимает `closed`, `skipped`, `failed` или `unavailable`. Даже `closed` не гарантирует награду. **Выдавай её один раз только при `rewarded == true`**. Обрабатывай исключение в вызывающем коде, возвращай доступ к интерфейсу в `finally` и соблюдай текущее состояние паузы. Убери старую выдачу награды через подписку Bridge, иначе возможна повторная выдача. [Межстраничная реклама Playgama](https://wiki.playgama.com/playgama/bridge-sdk/api/advertisement/interstitial) и [реклама с наградой](https://wiki.playgama.com/playgama/bridge-sdk/api/advertisement/rewarded).

## Сетевые комнаты

На Kimicu включи «Мультиплеер» в карточке опубликованной игры. Для сетевой игры на Playgama добавь при экспорте **публичный** токен из раздела Bridge SaaS → Multiplayer в [кабинете Playgama](https://developer.playgama.com/). Он попадёт в `saas.publicToken`. Проверь `s.rooms` перед показом сетевых режимов. Комнаты Playgama работают через их собственный сервис в статусе beta. Код комнаты одной площадки не открывает комнату другой. [Условия и API Playgama Multiplayer](https://wiki.playgama.com/playgama/bridge-sdk/api/multiplayer).

Вызывай методы из правого столбца через `KimicuSdk.Rooms`. Подпишись на `KimicuSdk.Rooms.Changed` до первой попытки входа.

| `Bridge.multiplayer` | `KimicuSdk.Rooms` |
| --- | --- |
| `CreateRoom(options, callback)` | `await CreateAsync(4, "default", "1")` для приватной комнаты |
| `JoinOrCreateRoom(options, callback)` | `await QuickAsync(4, "default", "1")` для подбора или создания комнаты |
| `launchRoomId`, `JoinRoom(...)` | Прочитай `InviteCode` после инициализации и явно вызови `await JoinAsync(code, "1")` |
| `room`, `players`, `isHost` | `await StateAsync()` вернёт `RoomState` или `null` |
| `Send(type, data, MultiplayerTarget.Host)` | `await SendAsync(type, dataJson, "host")` |
| `SetSyncState(world)` | `await SnapshotAsync(dataJson)` доступен ведущему |
| `InviteToRoom(...)` | `await InviteAsync()` из обработчика нажатия. При отказе предложи скопировать код комнаты |
| `LeaveRoom()` | `await LeaveAsync()` перед сменой комнаты |

Методы входа возвращают состояние комнаты. Вместимость составляет 2–16 человек. Для подбора передай согласованные вместимость, режим и **строку версии сетевого протокола**. Увеличь версию при несовместимых изменениях. Playgama сопоставляет весь фильтр, включая типы значений. Старый фильтр с числовой версией `1` будет отличаться от строковой `"1"`. Вход по коду также проверяет версию.

`KimicuSdk.Rooms.Changed` получает один объект `RoomEvent`. Выбирай действие по `e.name` и снимай подписку при закрытии экрана.

| Имя | Поля |
| --- | --- |
| `state` | `e.state` с участниками, ведущим и `snapshotJson` |
| `message` | `e.from`, `e.type` и `e.dataJson` |
| `snapshot` | `e.from` и `e.dataJson` с полным снимком |
| `host` | `e.hostId`, `e.isHost` и `e.snapshotJson` при смене ведущего |
| `connection` | `e.status` при изменении подключения |
| `left` | `e.reason` при выходе или потере места |

- `InviteLinkAsync()` возвращает на Kimicu ссылку вида `/game/<id>?room=<код>` для открытой комнаты. На Playgama метод возвращает `null`, для приглашения используется встроенное действие площадки. Даже когда ссылка запускает сборку автоматически, вход в комнату выполняет код игры.
- Получателем `SendAsync` может быть `"others"`, `"all"`, `"host"` или один `playerId`. В сообщении передавай до 16 КиБ JSON, в снимке — до 32 КиБ. При переходе со старого `SetSyncState` учти, что адаптер Playgama оборачивает снимок в поле `data`. Учитывай также ограничения самого Bridge по общему потоку сообщений и снимков.
- Во время обрыва сообщения пропускаются. После восстановления сверяй состав, ведущего и последний снимок. На Kimicu место сохраняется на 60 секунд после обнаружения обрыва, на Playgama — до двух минут. Перезапуск страницы не гарантирует возврат прежнего `playerId`. [Подробнее о комнатах Kimicu](https://games.kimicu.online/docs/rooms).
- У общего API нет выбора региона, просмотра списка комнат и произвольных свойств комнаты и участника. Схему обмена данными согласуй до обновления клиентов.

## Проверка перед заменой действующей версии

1. **Открой WebGL в браузере.** Проверь единственную инициализацию, локализацию, восстановление данных и первый доступный кадр. Переключи вкладки, отключи звук, вернись после рекламы. Пользовательская пауза должна сохраниться.
2. **Проверь прогресс.** Сравни старый и новый формат на тестовом профиле. Обнови страницу после записи. Отдельно пройди путь игрока, который пропустил промежуточную версию. Перед откатом убедись, что старая сборка умеет читать текущие данные.
3. **Сверь аналитику и рекламу.** На обычном профиле проверь один старт и одно завершение за попытку. В разрешённом тестовом режиме площадки проверь завершённый, закрытый без награды и недоступный показ.
4. **Открой два независимых окна.** Проверь вход по приглашению, несовместимую версию, сообщение ведущему, смену ведущего и восстановление по снимку. Проведи проверку отдельно на каждой площадке.
5. **Проверь экспортированный ZIP.** В [разделе SDK](https://games.kimicu.online/studio/sdk) запусти проверку файлов и скачай архив. В корне рядом с `index.html` проверь `playgama-bridge-config.json` и `kimicu-playgama.js`. Экспорт создаёт пустую конфигурацию либо добавляет только публичный токен. Сверь со старой [конфигурацией Playgama](https://wiki.playgama.com/playgama/bridge-sdk/config) и восстанови нужные настройки, например соответствия рекламных мест, в копии для Playgama. Запусти её до замены действующей версии.

**Пределы общего API.** `await KimicuSdk.BalanceAsync()` возвращает `long?` только для вошедшего игрока на Kimicu, за пределами предпросмотра. На Playgama возвращается `null`. Покупки и списание Kim коинов через этот метод недоступны. Отдельные вызовы Bridge для авторизации, платёжных операций, баннеров, достижений и таблиц лидеров не имеют прямой замены. Если от них зависит существующая игра, сохрани соответствующую интеграцию в отдельной сборке до переноса этих функций.
