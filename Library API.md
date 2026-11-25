# Library API

Справочник публичного API библиотеки `escontroller`. Документация сверена с исходным кодом ветки `main` на коммите [`c2aa3b0`](https://github.com/lluinty/escontroller-dev/commit/c2aa3b041cc1da9d298b8e281accf9e9937d407b) от 25 ноября 2026 года.

> Проект находится в pre-alpha; API может изменяться. При расхождении документации с реализацией фактическим источником истины являются исходники.

## Содержание

- [Архитектура](#архитектура)
- [Core](#core): [CoreController](#corecontroller), [ICoreModule](#icoremodule), [CoreModule](#coremodule), [ActionId](#actionid), [MovementActions](#movementactions)
- [CoreModules](#coremodules): [CheckGround](#checkground), [ActionsController](#actionscontroller), [ActionsPermissionsController](#actionspermissionscontroller)
- [GameModules](#gamemodules)
- [Общие замечания](#общие-замечания)

## Архитектура

```text
Core
├── CoreController
├── CoreModule / ICoreModule
├── ActionId
└── MovementActions

CoreModules
├── CheckGround
├── ActionsController
└── ActionsPermissionsController

GameModules
└── Пока не реализованы
```

**Core** предоставляет инфраструктуру и общие контракты. **CoreModules** — подключаемые общие сервисы, наследующиеся от `CoreModule`. **GameModules** предназначены для конкретных игровых систем; на проверенном коммите соответствующие классы отсутствуют. Игровые модули могут использовать Core и CoreModules, но ядро не должно зависеть от конкретной игровой логики.

## Core

### CoreController

`CoreController` — центральный компонент ядра. Он предоставляет общие зависимости и управляет регистрацией, инициализацией, приостановкой и уничтожением подключённых `CoreModule`.

**Исходный файл:** [`Assets/Scripts/Core/CoreController.cs`](Assets/Scripts/Core/CoreController.cs)  
**Namespace:** `Core`  
**Тип:** `public class CoreController : MonoBehaviour`  
**Зависимости:** `Rigidbody` на том же GameObject либо назначенная ссылка в Inspector.

#### Назначение и ответственность

- Предоставляет физическое тело через `CoreRigidbody`.
- Раздельно хранит зарегистрированные и успешно инициализированные модули.
- Управляет жизненным циклом модулей, не реализуя их игровую логику.
- Приостанавливает и восстанавливает компоненты без повторной инициализации.
- Обеспечивает безопасное удаление и уничтожение модулей, включая операции из пользовательских callback-ов.

#### Жизненный цикл

Внутреннее состояние контроллера состоит из четырёх значений:

| Состояние | Значение |
|---|---|
| `Uninitialized` | Первая активация ядра ещё не произошла. |
| `Running` | Ядро работает; Add/Remove-запросы разрешены. |
| `Suspended` | Ядро временно выключено; регистрация и успешная инициализация сохранены. |
| `Destroying` | Началось окончательное уничтожение; публичные операции запрещены. |

1. В `Awake()` контроллер получает или проверяет `Rigidbody`. Инициализация модулей здесь не запускается.
2. При первом `OnEnable()` контроллер переходит из `Uninitialized` в `Running` и выполняет начальную инициализацию списка.
3. При `OnDisable()` контроллер переходит в `Suspended`. Сначала сохраняется фактическое значение `module.enabled` для каждого зарегистрированного модуля, затем модули блокируются со стороны ядра. `Initialize()` и `Deinitialize()` не вызываются.
4. При повторном `OnEnable()` ядро снимает блокировку и восстанавливает сохранённые значения `enabled`. Уже инициализированные модули повторно не инициализируются.
5. При `OnDestroy()` контроллер переходит в `Destroying`, запрещает новые публичные запросы и деинициализирует каждый успешно инициализированный модуль не более одного раза.

Обычное выключение отдельного `CoreModule` не удаляет его из коллекций и не завершает его инициализацию. Деактивация родительского GameObject также приводит к lifecycle-переходу ядра: контроллер рассматривает `OnDisable()` как временную приостановку, а последующий `OnEnable()` — как восстановление.

Если обязательный `Rigidbody` не найден, контроллер выводит ошибку и отключает себя. При повторном включении он повторяет проверку.

#### Public API

##### `CoreRigidbody`

**Тип:** `Rigidbody`. Доступ только для чтения. Возвращает назначенное или найденное на том же GameObject физическое тело. Может быть `null`, если компонент отсутствует.

```csharp
Rigidbody body = core.CoreRigidbody;
if (body)
    body.AddForce(Vector3.up * 5f, ForceMode.Impulse);
```

##### `CoreModules`

**Тип:** `IReadOnlyCollection<CoreModule>`. Живое read-only-представление всех зарегистрированных модулей. Наличие модуля в этой коллекции не означает, что его инициализация завершилась успешно.

```csharp
foreach (CoreModule module in core.CoreModules)
    Debug.Log(module.name);
```

Изменения списка, выполненные контроллером, видны через ранее полученное представление. В отличие от простого приведения внутреннего List к `IReadOnlyCollection`, возвращаемый wrapper не позволяет изменять исходный список через cast. Это не снимок: не изменяйте коллекцию во время её обхода; для итерации, в которой могут возникать операции с реестром, предварительно создайте копию.

##### `InitializedCoreModules`

**Тип:** `IReadOnlyCollection<CoreModule>`. Живое read-only-представление зарегистрированных модулей, для которых `Initialize()` завершился с результатом `true`.

```csharp
foreach (CoreModule module in core.InitializedCoreModules)
    Debug.Log($"Initialized: {module.name}");
```

Выключенный через `module.enabled = false` модуль остаётся в этой коллекции. Регистрация, успешная инициализация и активность Unity-компонента учитываются раздельно.

##### `AddCoreModule(CoreModule module)`

```csharp
public bool AddCoreModule(CoreModule module)
```

Запрашивает регистрацию модуля.

**Параметры:** `module` — экземпляр `CoreModule`. Null/destroyed-ссылки не принимаются.

**Возвращает:** `true`, если запрос принят; `false`, если он отклонён. `true` не гарантирует успешную инициализацию или немедленное изменение коллекции: запрос может быть отложен до конца текущей синхронизации.

**Пример:**

```csharp
if (!core.AddCoreModule(checkGround))
    Debug.LogWarning("Запрос на добавление CheckGround отклонён.");
```

**Пример с проверкой результата инициализации:**

```csharp
bool accepted = core.AddCoreModule(actionsController);
bool initialized = false;

if (accepted)
{
    foreach (CoreModule module in core.InitializedCoreModules)
    {
        if (module == actionsController)
        {
            initialized = true;
            break;
        }
    }
}
```

Вызов разрешён только в состоянии `Running`. Уже зарегистрированный модуль и повторный ожидающий запрос на добавление отклоняются. Если `Initialize()` возвращает `false` или выбрасывает исключение, модуль удаляется из реестра, а `Deinitialize()` не вызывается: частичную очистку должна выполнить сама реализация `Initialize()`.

##### `RemoveCoreModule(CoreModule module)`

```csharp
public bool RemoveCoreModule(CoreModule module)
```

Запрашивает удаление зарегистрированного модуля.

**Параметры:** `module` — модуль, который требуется отключить от ядра.

**Возвращает:** `true`, если запрос принят; `false`, если запрос отклонён. При отложенном удалении `true` означает только принятие запроса.

**Пример:**

```csharp
if (!core.RemoveCoreModule(checkGround))
    Debug.LogWarning("Запрос удаления CheckGround отклонён.");
```

Вызов разрешён только в состоянии `Running`. Метод не уничтожает Unity-компонент и не вызывает `Destroy()`. Успешно инициализированный модуль при обработке запроса проходит `Deinitialize()`.

#### Поведение и ограничения

- Запросы Add/Remove, поступающие во время синхронизации, помещаются в типизированную FIFO-очередь. Обработка не прерывается после первой операции.
- Если контроллер перешёл в `Suspended` до обработки отложенного публичного запроса, этот запрос отменяется. Внутреннее уведомление об уничтожении обрабатывается и в приостановленном состоянии.
- Исключения из `Initialize()` и `Deinitialize()` логируются. Ошибка одного модуля не прерывает обработку остальных.
- Повторный вход в lifecycle-переход не продолжает устаревший проход: контроллер проверяет версию перехода после пользовательских callback-ов.
- `OnValidate()` предупреждает о null/Missing-ссылках и повторяющихся ссылках. Runtime-синхронизация дополнительно очищает список от таких записей.
- Производные модули не должны скрывать Unity-callback-и `OnEnable()`, `OnDisable()` и `OnDestroy()` базового `CoreModule`. Для пользовательской логики активности предназначены `OnModuleEnabled()` и `OnModuleDisabled()`.

**Tags:** `#core #controller #module-lifecycle`


### ICoreModule

`ICoreModule` — контракт инициализации и деинициализации подключаемого модуля.

**Исходный файл:** [`Assets/Scripts/Core/ICoreModule.cs`](Assets/Scripts/Core/ICoreModule.cs)  
**Namespace:** `Core`  
**Тип:** `public interface ICoreModule`

#### Public API

##### `Initialize(CoreController core)`

**Сигнатура:**

```csharp
public interface ICoreModule
{
    bool Initialize(CoreController core);
    void Deinitialize();
}
```

Получает ссылку на ядро и подготавливает модуль к работе. Должен возвращать `true` только после полного успеха.

**Возвращает:**
- `true` — модуль успешно инициализирован;
- `false` — инициализация не состоялась.

Если метод возвращает `false` или выбрасывает исключение, модуль не включается в `InitializedCoreModules` и `Deinitialize()` для этого неуспешного цикла не вызывается. Частично созданные ресурсы необходимо откатить внутри `Initialize()` до возврата или выброса исключения.

##### `Deinitialize()`

**Сигнатура:**

```csharp
void Deinitialize();
```

Освобождает состояние и ресурсы успешного цикла инициализации. В штатном сценарии вызывается базовым `CoreModule` не более одного раза за цикл.

**Пример:**

```csharp
public override void Deinitialize()
{
    _core = null;
}
```

Для подключения через `CoreController` недостаточно только реализовать интерфейс: компонент должен наследоваться от `CoreModule`, так как именно этот тип хранится в коллекциях контроллера.

**Tags:** `#core #module-contract`


### CoreModule

`CoreModule` — абстрактный базовый класс компонентов, подключаемых к `CoreController`. Он реализует `ICoreModule` и централизует Unity lifecycle-callback-и.

**Исходный файл:** [`Assets/Scripts/Core/CoreModule.cs`](Assets/Scripts/Core/CoreModule.cs)  
**Namespace:** `Core`  
**Тип:** `public abstract class CoreModule : MonoBehaviour, ICoreModule`

#### Public API

Каждый производный класс обязан реализовать:

```csharp
public abstract bool Initialize(CoreController core);
public abstract void Deinitialize();
```

Базовый класс помечает модуль успешно инициализированным только после того, как `Initialize()` вернул `true`. Если инициализация не удалась, `Deinitialize()` не вызывается. Для успешного цикла базовый класс гарантирует не более одного вызова `Deinitialize()`, даже если очистка инициирует повторные lifecycle-callback-и.

Для реакции на активность компонента доступны защищённые hooks:

```csharp
protected virtual void OnModuleEnabled();
protected virtual void OnModuleDisabled();
```

- `OnModuleEnabled()` вызывается после успешной инициализации, когда компонент включён, активен в иерархии и контроллер находится в `Running`.
- `OnModuleDisabled()` вызывается при выключении активного модуля, приостановке ядра или деинициализации.
- Обычное выключение компонента не вызывает `Deinitialize()` и не удаляет модуль из `InitializedCoreModules`.

Базовый класс самостоятельно реализует Unity-callback-и `OnEnable()`, `OnDisable()` и `OnDestroy()`. Производные классы не должны объявлять методы с этими именами: иначе они могут скрыть централизованную обработку жизненного цикла. Используйте `OnModuleEnabled()` и `OnModuleDisabled()`.

**Пример реализации:**

```csharp
public sealed class ExampleModule : CoreModule
{
    private CoreController _core;

    public override bool Initialize(CoreController core)
    {
        if (!core || !core.CoreRigidbody)
            return false;

        _core = core;
        return true;
    }

    public override void Deinitialize()
    {
        _core = null;
    }

    protected override void OnModuleEnabled()
    {
        // Включить пользовательскую активную логику.
    }

    protected override void OnModuleDisabled()
    {
        // Приостановить логику, не очищая ресурсы всего цикла.
    }

}
```

**Tags:** `#core #module-base`


### ActionId

Типизированный идентификатор действия.

**Исходный файл:** [`Assets/Scripts/Core/ActionId.cs`](Assets/Scripts/Core/ActionId.cs)  
**Namespace:** `Core`  
**Тип:** `public readonly struct ActionId : IEquatable<ActionId>`

#### Конструктор `ActionId(string value)`

Создаёт идентификатор. Выбрасывает `ArgumentException`, если `value` равен null или пустой строке. Строка из пробелов допускается.

```csharp
var interact = new ActionId("Interaction.Use");
```

#### `Value`

**Тип:** `string`; только чтение. Исходное строковое значение.

#### `IsValid`

**Тип:** `bool`; только чтение. Возвращает `false`, если Value равен null или пустой строке. Для `default(ActionId)` возвращает `false`; строка из пробелов считается валидной.

```csharp
ActionId uninitialized = default;
bool valid = uninitialized.IsValid; // false
```

#### Сравнение

- `Equals(ActionId other)` и `Equals(object obj)` сравнивают строковое значение.
- `GetHashCode()` возвращает хеш-код Value.
- `==` и `!=` сравнивают Value.

Сравнение регистрозависимое: `Movement.Jump` и `movement.jump` — разные идентификаторы.

**Tags:** `#core #identifier #actions`

### MovementActions

Статический каталог стандартных идентификаторов перемещения.

**Исходный файл:** [`Assets/Scripts/Core/ActionContracts.cs`](Assets/Scripts/Core/ActionContracts.cs)  
**Namespace:** `Core`  
**Тип:** `public static class MovementActions`

| Поле | Значение | Назначение |
|---|---|---|
| `Move` | `Movement.Move` | Перемещение |
| `Run` | `Movement.Run` | Бег |
| `Jump` | `Movement.Jump` | Прыжок |

Все поля — `public static readonly ActionId`. Каталог задаёт только идентификаторы и не реализует сами действия.

```csharp
permissions.BlockAction(MovementActions.Run, "Stamina");
actions.AddAction(MovementActions.Jump, "PlayerMovement");
```

**Tags:** `#core #action-catalog`

## CoreModules

Все перечисленные компоненты наследуются от `CoreModule`.

### CheckGround

Проверяет пересечение сферы с объектами выбранных слоёв и публикует результат в `IsGrounded`.

**Исходный файл:** [`Assets/Scripts/Core/CoreModules/CheckGround.cs`](Assets/Scripts/Core/CoreModules/CheckGround.cs)  
**Namespace:** `Core.CoreModules`  
**Тип:** `public class CheckGround : CoreModule`

#### Настройки Inspector

| Поле | Тип | Назначение |
|---|---|---|
| `groundCheckRadius` | `float` | Радиус сферы |
| `groundCheckVerticalOffset` | `float` | Дополнительное вертикальное смещение центра сферы |
| `groundCheckMask` | `LayerMask` | Маска проверяемых слоёв; нулевая маска не допускается |

Эти поля приватные и сериализованные: они доступны в Inspector, но не являются публичными членами C# API.

#### Работа

В каждом `FixedUpdate()`, пока модуль инициализирован, выполняется `Physics.CheckSphere()`. Центр сферы:

```csharp
_rigidbody.position +
    Vector3.up * (groundCheckRadius + groundCheckVerticalOffset)
```

Триггеры игнорируются (`QueryTriggerInteraction.Ignore`). Если Rigidbody после инициализации потерян, модуль логирует ошибку и запрашивает удаление у CoreController.

#### Public API

- `bool IsGrounded { get; private set; }` — результат последней проверки; до первого FixedUpdate после инициализации значение по умолчанию `false`.
- `Initialize(CoreController core)` — проверяет ненулевую маску, CoreController и его Rigidbody; возвращает `false`, если обязательная зависимость отсутствует.
- `Deinitialize()` — очищает ссылки на Rigidbody и CoreController и сбрасывает внутренний флаг инициализации.

Методы жизненного цикла обычно вызывает ядро, а не пользовательский код напрямую.

**Tags:** `#core-modules #ground-check #physics`

### ActionsController

Реестр зарегистрированных действий и их авторов. Одно действие может иметь несколько авторов; запись действия удаляется после удаления последнего автора.

**Исходный файл:** [`Assets/Scripts/Core/CoreModules/ActionsController.cs`](Assets/Scripts/Core/CoreModules/ActionsController.cs)  
**Namespace:** `Core.CoreModules`  
**Тип:** `public class ActionsController : CoreModule`

#### Public API

- `IReadOnlyCollection<ActionId> CurrentActions { get; }` — ключи зарегистрированных действий. Возвращается представление ключей внутреннего словаря, а не копия.
- `void AddAction(ActionId actionId, string authorId)` — регистрирует действие за автором.
- `void RemoveAction(ActionId actionId, string authorId)` — снимает регистрацию действия с автора; удаляет действие из реестра, когда авторов больше нет.
- `Initialize(CoreController core)` / `Deinitialize()` — методы жизненного цикла CoreModule.

Для AddAction/RemoveAction требуется успешная инициализация модуля, валидный ActionId и непустой authorId. При некорректных аргументах, неизвестном действии/авторе или вызове до инициализации операция игнорируется с предупреждением. Повторная регистрация одного автора не создаёт дубликат.

```csharp
actions.AddAction(MovementActions.Jump, "PlayerMovement");
bool registered = actions.CurrentActions.Contains(MovementActions.Jump);
actions.RemoveAction(MovementActions.Jump, "PlayerMovement");
```

`Initialize` возвращает `false` при null `CoreController`; в противном случае устанавливает внутренний флаг готовности API. Ссылку на `CoreController` модуль не сохраняет. `Deinitialize` сбрасывает флаг инициализации, но не очищает реестр действий: зарегистрированные пары `ActionId` / `authorId` сохраняются в текущем экземпляре компонента.

**Tags:** `#core-modules #actions #registry`

### ActionsPermissionsController

Управляет доступностью действий с помощью идентификаторов блокировщиков. Действие разрешено, пока для него не зарегистрирован ни один блокировщик.

**Исходный файл:** [`Assets/Scripts/Core/CoreModules/ActionsPermissionsController.cs`](Assets/Scripts/Core/CoreModules/ActionsPermissionsController.cs)  
**Namespace:** `Core.CoreModules`  
**Тип:** `public class ActionsPermissionsController : CoreModule`

#### Public API

- `bool CanPerform(ActionId action)` — возвращает `false` для невалидного ActionId; для валидного — `true`, если нет блокировщиков. Не требует инициализации.
- `void BlockAction(ActionId action, string blockerId)` — добавляет блокировщик. Требуются успешная инициализация, валидный ActionId и непустой blockerId.
- `void UnblockAction(ActionId action, string blockerId)` — удаляет блокировщик; когда блокировщиков не остаётся, действие становится доступным.
- `Initialize(CoreController core)` / `Deinitialize()` — методы жизненного цикла CoreModule.

Повторная блокировка одним blockerId не создаёт дубликат. Некорректные аргументы, неизвестный блокировщик или вызов Block/Unblock до инициализации приводят к предупреждению; методы ничего не возвращают. Текущая реализация не очищает словарь блокировок при Deinitialize.

```csharp
permissions.BlockAction(MovementActions.Jump, "Stamina");

if (permissions.CanPerform(MovementActions.Jump))
    Debug.Log("Jump is allowed");

permissions.UnblockAction(MovementActions.Jump, "Stamina");
```

**Tags:** `#core-modules #actions #permissions`

## GameModules

На коммите, указанном в начале документа, классы GameModules в репозитории отсутствуют. Раздел сохранён как архитектурная категория для будущих игровых систем; публичный API здесь пока не описывается.

## Общие замечания

- Для подключения через `CoreController` модуль должен наследоваться от `CoreModule`. Произвольный `MonoBehaviour`, который только реализует `ICoreModule`, штатными методами `AddCoreModule()` и `RemoveCoreModule()` не принимается.
- `CoreModules` показывает компоненты из списка ядра, а `InitializedCoreModules` — только те, чья инициализация завершилась успешно.
- `Initialize()` должен возвращать `true` только после успешной подготовки модуля. При `false` или исключении `Deinitialize()` не вызывается; частичную очистку выполняет сам модуль.
- `Deinitialize()` вызывается только для успешно инициализированного цикла и не более одного раза.
- `ActionsController` отвечает за регистрацию действий и авторов. `ActionsPermissionsController` отвечает за блокировки выполнения. Это независимые модули.
- `ActionId` можно создать через `default`, несмотря на проверки в конструкторе. Перед регистрацией и блокировкой проверяйте `IsValid`.
- `CheckGround.IsGrounded` обновляется в `FixedUpdate()`, поэтому в других методах Unity читается результат последней выполненной физической проверки.
- Уничтожением модулей занимается базовый `CoreModule`; встроенным производным модулям не требуется вручную вызывать `RemoveCoreModule()` из `OnDestroy()`.

---

*Документ отражает публичный контракт CoreModules после реализации жизненного цикла из Issue #12.*
