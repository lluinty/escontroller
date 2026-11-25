# Library API

Справочник публичного API библиотеки `escontroller`. Документация сверена с исходным кодом ветки `main` на коммите [`735d646`](https://github.com/lluinty/escontroller-dev/commit/735d6460d855e13f8c4a0d836dc1f785f592e061) от 25 ноября 2026 года.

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

Центральный компонент ядра. Хранит подключённые модули, управляет их инициализацией и деинициализацией, предоставляет ссылку на физическое тело.

**Исходный файл:** [`Assets/Scripts/Core/CoreController.cs`](Assets/Scripts/Core/CoreController.cs)  
**Namespace:** `Core`  
**Тип:** `public class CoreController : MonoBehaviour`

#### Жизненный цикл

1. В `Awake()` ядро проверяет ссылку на Rigidbody. Если она не назначена в Inspector, выполняется `GetComponent<Rigidbody>()` на том же GameObject.
2. Если Rigidbody не найден, выводится ошибка, `CoreController.enabled` устанавливается в `false`, и модули не инициализируются.
3. При наличии Rigidbody запускается синхронизация списка модулей: ещё не инициализированные модули получают `Initialize(this)`, а больше не подключённые — `Deinitialize()`.
4. В Editor `OnValidate()` проверяет список на null-ссылки и дубликаты и выводит предупреждения. Метод не удаляет элементы и не запускает инициализацию.

#### Public API

##### `CoreRigidbody`

**Тип:** `Rigidbody`; только чтение. Возвращает Rigidbody, назначенный через Inspector или найденный в `Awake()`.

```csharp
Rigidbody body = core.CoreRigidbody;
body.AddForce(Vector3.up * 5f, ForceMode.Impulse);
```

##### `CoreModules`

**Тип:** `IReadOnlyCollection<CoreModule>`; только чтение через объявленный интерфейс. Содержит модули из сериализованного списка `coreModules`. Наличие здесь не означает, что модуль успешно инициализирован.

```csharp
foreach (CoreModule module in core.CoreModules)
    Debug.Log(module);
```

Свойство возвращает сам внутренний список через интерфейс, а не копию или read-only wrapper. Не изменяйте его через приведение типа; используйте методы контроллера.

##### `InitializedCoreModules`

**Тип:** `IReadOnlyCollection<CoreModule>`; только чтение. Содержит модули, для которых `Initialize(this)` вернул `true`.

```csharp
foreach (CoreModule module in core.InitializedCoreModules)
    Debug.Log($"Initialized: {module.name}");
```

Возвращается внутренняя коллекция, а не отдельный снимок.

##### `AddCoreModule(CoreModule module)`

```csharp
public void AddCoreModule(CoreModule module)
```

Добавляет модуль и запускает синхронизацию. Null-ссылки, уже присутствующие модули и экземпляры, ожидающие добавления, отклоняются с предупреждением. Если синхронизация уже выполняется, запрос ставится во внутреннюю очередь. При неудачной инициализации контроллер пытается вызвать `Deinitialize()` и удаляет модуль из списка. Метод возвращает `void`.

```csharp
core.AddCoreModule(checkGround);
```

##### `RemoveCoreModule(CoreModule module)`

```csharp
public bool RemoveCoreModule(CoreModule module)
```

Запрашивает удаление модуля. Возвращает `false` для null-ссылки; при немедленном удалении также возвращает `false`, если модуль не найден. Возвращает `true`, если модуль удалён или запрос поставлен в очередь.

```csharp
bool requestAccepted = core.RemoveCoreModule(checkGround);
```

Вне процесса синхронизации модуль удаляется из списка, затем запускается синхронизация и деинициализация. Во время синхронизации запрос ставится в очередь без предварительной проверки наличия модуля. Метод не уничтожает Unity-компонент и не вызывает `Destroy()`.

#### Поведение и ограничения

- Повторный вход в синхронизацию во время уже выполняющегося прохода игнорируется.
- Исключения из `Initialize()` и `Deinitialize()` перехватываются и логируются.
- После неудачного `Initialize()` ядро пытается вызвать `Deinitialize()`; модуль должен безопасно очищать и частично созданное состояние.
- Add/Remove, вызванные во время синхронизации, ставятся в очередь. В текущей реализации обработка очереди может завершиться досрочно после успешного добавления одного отложенного модуля; не полагайтесь на обработку всех накопленных операций за один проход.
- `OnValidate()` — Editor-проверка, а не runtime-механизм валидации.

**Tags:** `#core #controller #module-lifecycle`

### ICoreModule

Контракт жизненного цикла модуля.

**Исходный файл:** [`Assets/Scripts/Core/ICoreModule.cs`](Assets/Scripts/Core/ICoreModule.cs)  
**Namespace:** `Core`  
**Тип:** `public interface ICoreModule`

```csharp
public interface ICoreModule
{
    bool Initialize(CoreController core);
    void Deinitialize();
}
```

- `Initialize(CoreController core)` получает ядро и возвращает `true`, если модуль готов к работе, иначе `false`.
- `Deinitialize()` освобождает ссылки и состояние, созданные при инициализации.

```csharp
public override bool Initialize(CoreController core)
{
    if (!core) return false;
    _core = core;
    return true;
}

public override void Deinitialize()
{
    _core = null;
}
```

Одной реализации интерфейса недостаточно для подключения через `CoreController`: его список и методы принимают именно `CoreModule`.

**Tags:** `#core #module-contract`

### CoreModule

Абстрактный базовый класс Unity-компонентов, подключаемых к `CoreController`.

**Исходный файл:** [`Assets/Scripts/Core/CoreModule.cs`](Assets/Scripts/Core/CoreModule.cs)  
**Namespace:** `Core`  
**Тип:** `public abstract class CoreModule : MonoBehaviour, ICoreModule`

Объявляет абстрактные методы:

```csharp
public abstract bool Initialize(CoreController core);
public abstract void Deinitialize();
```

Каждый конкретный модуль обязан реализовать оба метода и самостоятельно проверить необходимые ему зависимости.

```csharp
public sealed class ExampleModule : CoreModule
{
    private CoreController _core;

    public override bool Initialize(CoreController core)
    {
        if (!core) return false;
        _core = core;
        return true;
    }

    public override void Deinitialize() => _core = null;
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

`Initialize` возвращает `false` при null CoreController, иначе сохраняет ссылку и включает API. `Deinitialize` сбрасывает ссылку и флаг инициализации.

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

- `CoreController` принимает только компоненты, наследующиеся от `CoreModule`. Одной реализации `ICoreModule` недостаточно.
- В штатном сценарии жизненным циклом модулей управляет `CoreController`; прямой вызов Initialize/Deinitialize из пользовательского кода не требуется.
- Приватные сериализованные поля Inspector не являются публичным C# API.
- `ActionId` — структура, поэтому `default(ActionId)` возможен; перед использованием проверяйте `IsValid`.
- `ActionsController` и `ActionsPermissionsController` независимы: регистрация действия в первом не меняет разрешения во втором.
- Встроенные модули вызывают `RemoveCoreModule(this)` из `OnDestroy()`. Их удаление из Unity-сцены до успешной инициализации может привести к обращению к неустановленной ссылке на CoreController.
- Компоненты используют Unity API и должны работать в контексте Unity lifecycle.

---

*Справочник описывает фактическое состояние реализации, а не целевую архитектуру будущих версий.*
