# Kimicu Games SDK для Unity

Готовый пакет для Unity 6 и веб-сборок. Один API C# для Kimicu Games и копии, экспортированной из кабинета для Playgama. В редакторе и нативных сборках код компилируется, `KimicuSdk.IsAvailable` возвращает `false`.

[Установка и примеры](https://games.kimicu.online/docs/unity) · [Переход с Playgama Bridge](Documentation~/Migration.md) · [Версии](CHANGELOG.md)

## Установка

Установи Git и перезапусти Unity Hub, если редактор ещё не видит Git в PATH. В Unity открой **Window → Package Management → Package Manager → + → Install package from git URL** и вставь

```text
https://github.com/Kitgun1/kimicu-games-unity.git
```

- Для получения последующих изменений выбери **Kimicu Games SDK → Update**. Если кнопки нет, снова добавь тот же Git URL.
- Для выпуска с конкретной версией добавь `#v1.0.0` в конец URL. При обновлении замени тег на новый. Сохраняй `Packages/manifest.json` и `Packages/packages-lock.json` в системе контроля версий.
- Если раньше копировал файлы вручную, убери прежние `Kimicu.cs` и `Kimicu.jslib` после резервного коммита. Замени старый C# класс `Kimicu` на `KimicuSdk` с импортом `using Kimicu.Games;`. Для сборок со своим asmdef добавь ссылку на **Kimicu.Games**.

### Как проверить обновление

Открой в Package Manager пакет **Kimicu Games SDK**. В файле `Packages/packages-lock.json` у `online.kimicu.games` должны быть `"source": "git"` и `hash` нужного коммита. Git-версия привязана к этому коммиту до явного обновления. Если ссылка заканчивается на `#v1.0.0`, для перехода на последнюю версию снова установи адрес без тега. Изменять lock-файл вручную не нужно.

После обновления пересобери WebGL в чистую папку. Уже загруженные на портал ZIP остаются без изменений. Проверь новый архив в предпросмотре перед сменой опубликованной версии.

## Первый запуск

Вызови метод на главном потоке из своего загрузчика. Обработай ошибки чтения до включения автосохранения. Сообщи о готовности один раз, когда меню действительно принимает ввод.

```csharp
using System.Threading.Tasks;
using Kimicu.Games;

public static class PortalStartup
{
    public static async Task ConnectAsync()
    {
        if (!KimicuSdk.IsAvailable) return;
        var session = await KimicuSdk.InitAsync();
        // Примени session.language, session.sound, session.paused.
        // Здесь восстанови сохранение и подготовь первый экран.
        await KimicuSdk.ReadyAsync();
    }
}
```

В Package Manager есть необязательный пример **Samples → Start and pause**. Повесь компонент `KimicuStartAndPause` на первое доступное меню и свяжи его события в Inspector. Если используешь свой загрузчик, выбери один способ инициализации.

## Подготовка WebGL

1. Оставь включённым **Tools → Kimicu Games → Integrate SDK in WebGL Builds**. Сборка изменяет только итоговый `index.html`. Исходные сцены и шаблоны остаются на месте. Для независимых сборок эту опцию можно отключить. Настройка хранится локально для проекта.
2. Выбери стандартный шаблон Web и собери проект в пустую папку. Первым скриптом в `<head>` появится `/kimicu.js`. Если загрузчик нестандартный, дождись `window.__kimicuUnity.initialized` в коде запуска движка. Загрузка SDK инициализирует браузерную часть. Подписки C# подключаются при `InitAsync()`.
3. Упакуй содержимое с `index.html` в ZIP, открой [кабинет](https://games.kimicu.online/studio/games) и проверь предпросмотр. Локальный Build and Run не предоставляет портал.
4. Для Playgama скачай [отдельный ZIP](https://games.kimicu.online/docs/playgama). Убери прямое подключение Playgama Bridge из исходного WebGL. Экспорт добавляет его только в копию. Сохранения и сетевые комнаты площадок разделены.

## Возможности C#

| Задача | Метод или событие |
| --- | --- |
| Загрузка и звук | `InitAsync()`, `ProgressAsync(0..100)`, `ReadyAsync()`, `VisibilityChanged`, `SoundChanged` |
| Раунды | `StartAsync()`, `FinishAsync(score)` |
| Сохранение | `LoadAsync()`, `SaveAsync(json)`, `ReadPlaygamaAsync(key)` |
| Уровни и события | `LevelAsync(step, level, value)`, `EventAsync(name, value, level)` |
| Реклама | `InterstitialAsync(placement)`, `RewardedAsync(placement)`. Награда только по `result.rewarded` |
| Мультиплеер | `Rooms.CreateAsync()`, `Rooms.JoinAsync(code)`, `Rooms.QuickAsync()`, `Rooms.Changed`, `Rooms.SendAsync(...)`, `Rooms.LeaveAsync()` |
| Kim-коины | `BalanceAsync()`. Если баланс недоступен, вернётся `null` |

`LoadAsync()` возвращает содержание одного документа JSON или `null`, если сохранения нет. `SaveAsync(null)` очищает его. Не выполняй сброс при сетевой ошибке. Размер документа до 32 КиБ. Правила переноса из старых ключей описаны в [инструкции](Documentation~/Migration.md).

## Если игра не запускается

- **Класс KimicuSdk не найден.** Проверь импорт `using Kimicu.Games;`. Для кода внутри собственной сборки выбери её `.asmdef` и добавь ссылку на `Kimicu.Games` в Assembly Definition References.
- **В редакторе нет сессии.** Это ожидаемо. Проверь WebGL через предпросмотр игры. Убедись, что в готовом `index.html` есть ровно один скрипт `/kimicu.js` перед загрузчиком движка.
- **Нет прогресса после перехода с Bridge.** Сначала проверь `LoadAsync()`. Если сохранения ещё нет, в экспорте Playgama читай старый ключ через `ReadPlaygamaAsync(key)`. Сверь ID игры, пользователя и прежний тип хранилища. На Kimicu нет доступа к профилю Playgama. По ошибке чтения не записывай пустой прогресс.
- **Проверка рекламы вернула unavailable.** В предпросмотре и для администраторов показы отключены. Награду выдавай только по `result.rewarded`.

Проверено в Unity 6000.3.9f1 на Windows с установленным Web Build Support. Сборка WebGL прошла через IL2CPP и запуск в браузере. В проверке экспорта использовался локальный имитатор API Playgama.
