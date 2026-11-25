# Library API

Справочник публичного API библиотеки `escontroller`. Документ сверён с исходным кодом ветки `main` на коммите [`64a6589`](https://github.com/lluinty/escontroller-dev/commit/64a6589363e6de6fe545bb61c33dc21e3e7dd617) от 12 ноября 2026 года.

> API находится в активной разработке. При расхождении документации и реализации источником истины для фактических сигнатур и поведения являются исходники.

## Содержание

- [Core](#core)
  - [CoreController](#corecontroller)
  - [ICoreModule](#icoremodule)
  - [CoreModule](#coremodule)
  - [ActionId](#actionid)
  - [MovementActions](#movementactions)
- [CoreModules](#coremodules)
  - [CheckGround](#checkground)
  - [ActionsController](#actionscontroller)
  - [ActionsPermissionsController](#actionspermissionscontroller)
- [GameModules](#gamemodules)
- [Общие замечания](#общие-замечания)

---

## Core

Фундаментальные типы библиотеки. `Core` предоставляет общий компонент персонажа, контракт и базовый класс подключаемых модулей, а также общий тип идентификатора действия.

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

**Сигнатура:**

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

**Сигнатура:**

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

#### Обработка ошибок и реентерабельность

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
bool Initialize(CoreController core);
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

**Tags:** `#core #module-contract #initialization`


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

`ActionId` — типизированный идентификатор действия. Используется в модулях регистрации действий и управления разрешениями вместо строковых ключей.

**Исходный файл:** [`Assets/Scripts/Core/ActionId.cs`](Assets/Scripts/Core/ActionId.cs)  
**Namespace:** `Core`  
**Тип:** `public readonly struct ActionId : IEquatable<ActionId>`

#### Public API

##### `ActionId(string value)`

**Сигнатура:**

```csharp
public ActionId(string value)
```

Создаёт идентификатор действия из строки.

| Параметр | Тип | Описание и ограничения |
|---|---|---|
| `value` | `string` | Не может быть `null` или пустой строкой. |

**Возвращает:** новый `ActionId`.

**Примеры:**

```csharp
var interactAction = new ActionId("Interaction.Use");
```

```csharp
private static readonly ActionId OpenInventory =
    new ActionId("Inventory.Open");
```

**Исключения:** `ArgumentException`, если `value` равен `null` или пустой строке.

Строки, состоящие только из пробелов, конструктор принимает.

##### `Value`

**Тип:** `string`  
**Доступ:** только чтение.

Исходное строковое значение идентификатора.

```csharp
var action = new ActionId("Inventory.Open");
Debug.Log(action.Value);
```

##### `IsValid`

**Тип:** `bool`  
**Доступ:** только чтение.

Возвращает `true`, если `Value` не равен `null` и не является пустой строкой. Строки из одних пробелов считаются валидными.

```csharp
ActionId uninitialized = default;
bool isValid = uninitialized.IsValid; // false
```

Поскольку `ActionId` является структурой, значение `default(ActionId)` возможно, несмотря на проверки в конструкторе. Перед передачей идентификатора в API регистрации или блокировки действий проверяйте `IsValid`.

##### `Equals(ActionId other)`

**Сигнатура:** `public bool Equals(ActionId other)`

Сравнивает два идентификатора по строковому значению `Value`.

```csharp
var first = new ActionId("Movement.Jump");
var second = new ActionId("Movement.Jump");
bool equal = first.Equals(second); // true
```

##### `Equals(object obj)`

**Сигнатура:** `public override bool Equals(object obj)`

Возвращает `true`, если объект является `ActionId` с тем же значением. Для объекта другого типа возвращает `false`.

##### `GetHashCode()`

**Сигнатура:** `public override int GetHashCode()`

Возвращает хеш-код строкового значения `Value`. Согласован с `Equals()` и позволяет использовать `ActionId` в `Dictionary` и `HashSet`.

##### Операторы `==` и `!=`

**Сигнатуры:**

```csharp
public static bool operator ==(ActionId left, ActionId right);
public static bool operator !=(ActionId left, ActionId right);
```

Сравнивают идентификаторы по `Value` и согласованы с `Equals()`.

**Общие примечания:** сравнение строк регистрозависимое. `Movement.Move` и `movement.move` являются разными идентификаторами.

**Tags:** `#core #identifier #actions`

### MovementActions

`MovementActions` — статический каталог встроенных идентификаторов действий перемещения.

**Исходный файл:** [`Assets/Scripts/Core/ActionContracts.cs`](Assets/Scripts/Core/ActionContracts.cs)  
**Namespace:** `Core`  
**Тип:** `public static class MovementActions`

Все поля имеют тип `ActionId` и объявлены как `public static readonly`.

| Поле | Значение `ActionId.Value` | Назначение |
|---|---|---|
| `Move` | `Movement.Move` | Перемещение. |
| `Run` | `Movement.Run` | Бег. |
| `Jump` | `Movement.Jump` | Прыжок. |

**Примеры:**

```csharp
permissions.BlockAction(MovementActions.Run, "Stamina");
```

```csharp
actionsController.AddAction(MovementActions.Jump, "PlayerMovement");
```

Каталог содержит только идентификаторы. Он не реализует перемещение, бег или прыжок и не задаёт игровую логику этих действий.

**Tags:** `#core #action-catalog #movement`

---

## CoreModules

Общие подключаемые компоненты, наследующиеся от `CoreModule` и предоставляющие функциональность, которую могут использовать разные игровые системы.

### CheckGround

`CheckGround` — модуль проверки пересечения сферы с объектами выбранных слоёв.

**Исходный файл:** [`Assets/Scripts/Core/CoreModules/CheckGround.cs`](Assets/Scripts/Core/CoreModules/CheckGround.cs)  
**Namespace:** `Core.CoreModules`  
**Тип:** `public class CheckGround : CoreModule`  
**Зависимости:** `CoreController`, доступный через него `Rigidbody` и ненулевая `groundCheckMask`.

#### Назначение и работа

Компонент выполняет физическую проверку через `Physics.CheckSphere()` в `FixedUpdate()` и предоставляет результат в свойстве `IsGrounded`.

Центр сферы вычисляется относительно позиции Rigidbody:

```csharp
_rigidbody.position +
    Vector3.up * (groundCheckRadius + groundCheckVerticalOffset)
```

Триггеры игнорируются через `QueryTriggerInteraction.Ignore`.

#### Настройки Inspector

| Поле | Назначение |
|---|---|
| `groundCheckRadius` | Радиус сферы проверки. |
| `groundCheckVerticalOffset` | Дополнительное вертикальное смещение центра сферы. |
| `groundCheckMask` | Маска слоёв, с которыми выполняется проверка. |

Поля сериализованы, но не входят в публичный API: они доступны для настройки через Inspector.

#### Public API

##### `IsGrounded`

**Тип:** `bool`  
**Доступ:** публичное чтение, приватная запись.

Результат последней проверки. `true` означает, что сфера пересекается с объектом из `groundCheckMask`; `false` — что пересечения нет.

```csharp
if (checkGround.IsGrounded)
{
    Debug.Log("Character is grounded");
}
```

##### `Initialize(CoreController core)`

**Сигнатура:** `public override bool Initialize(CoreController core)`

Проверяет маску слоёв и ссылку на ядро, получает `core.CoreRigidbody` и включает обновление проверки.

Возвращает `true`, если все обязательные зависимости доступны. При отсутствии маски, ядра или Rigidbody возвращает `false`.

В штатном сценарии метод вызывается `CoreController`, когда модуль добавляется через `AddCoreModule()`.

##### `Deinitialize()`

**Сигнатура:** `public override void Deinitialize()`

Сбрасывает ссылки на `CoreController` и `Rigidbody`, а также флаг инициализации.

Метод не уничтожает компонент и не меняет настройки Inspector.

#### Примечания по жизненному циклу

- Если после инициализации модуль теряет ссылку на Rigidbody, он выводит ошибку и вызывает `RemoveCoreModule(this)`.
- В `OnDestroy()` модуль пытается удалить себя из `CoreController`.
- Текущий `OnDestroy()` обращается к `_coreController` без предварительной проверки на `null`. Поэтому уничтожение экземпляра, который ещё не был успешно инициализирован и не получил ссылку на ядро, может привести к `NullReferenceException`. Это ограничение текущей реализации, а не гарантия безопасного автоматического отключения.

**Tags:** `#core-modules #ground-check #physics`

### ActionsController

`ActionsController` — модуль Action Registry. Он хранит действия, зарегистрированные одним или несколькими авторами.

**Исходный файл:** [`Assets/Scripts/Core/CoreModules/ActionsController.cs`](Assets/Scripts/Core/CoreModules/ActionsController.cs)  
**Namespace:** `Core.CoreModules`  
**Тип:** `public class ActionsController : CoreModule`

#### Назначение и ответственность

- Регистрирует `ActionId` от имени автора `authorId`.
- Поддерживает несколько авторов для одного идентификатора.
- Удаляет действие из реестра только после удаления последнего автора.
- Не управляет разрешением на выполнение действия. Для этого предназначен `ActionsPermissionsController`.

`ActionsController` является отдельным компонентом. `CoreController` не предоставляет методы `AddAction()` или `RemoveAction()` и не проксирует `CurrentActions`. Вызывайте API непосредственно через ссылку на `ActionsController`.

#### Жизненный цикл

`Initialize(CoreController core)` проверяет ссылку на ядро, сохраняет её и разрешает операции регистрации и удаления. Метод возвращает `false`, если `core` равен `null`.

`Deinitialize()` очищает ссылку на ядро и отключает операции регистрации и удаления. Содержимое реестра при этом не очищается.

#### Public API

##### `CurrentActions`

**Тип:** `IReadOnlyCollection<ActionId>`  
**Доступ:** только чтение.

Коллекция идентификаторов, зарегистрированных хотя бы одним автором. Возвращается представление ключей внутреннего словаря, а не отдельная копия; оно отражает изменения реестра.

```csharp
bool moveRegistered = actionsController.CurrentActions
    .Contains(MovementActions.Move);
```

Для LINQ-метода `Contains()` может потребоваться `using System.Linq;`.

##### `AddAction(ActionId actionId, string authorId)`

**Сигнатура:**

```csharp
public void AddAction(ActionId actionId, string authorId)
```

Регистрирует действие от имени указанного автора.

| Параметр | Тип | Описание и ограничения |
|---|---|---|
| `actionId` | `ActionId` | Должен иметь `IsValid == true`. |
| `authorId` | `string` | Не может быть `null`, пустым или состоять только из пробелов. |

**Возвращает:** ничего (`void`).

**Пример — несколько авторов одного действия:**

```csharp
actionsController.AddAction(MovementActions.Move, "KeyboardInput");
actionsController.AddAction(MovementActions.Move, "GamepadInput");
```

**Поведение и ограничения:**

- Метод работает только после успешной инициализации.
- При невалидном `ActionId` или пустом `authorId` выводится предупреждение, состояние реестра не меняется.
- Повторное добавление того же `authorId` для того же `ActionId` не создаёт дубликат.
- Строковые идентификаторы авторов сравниваются с учётом регистра.

##### `RemoveAction(ActionId actionId, string authorId)`

**Сигнатура:**

```csharp
public void RemoveAction(ActionId actionId, string authorId)
```

Снимает регистрацию действия от имени конкретного автора.

| Параметр | Тип | Описание и ограничения |
|---|---|---|
| `actionId` | `ActionId` | Должен иметь `IsValid == true` и присутствовать в реестре. |
| `authorId` | `string` | Непустой идентификатор автора, ранее зарегистрировавшего действие. |

**Возвращает:** ничего (`void`).

**Пример:**

```csharp
actionsController.AddAction(MovementActions.Move, "KeyboardInput");
actionsController.AddAction(MovementActions.Move, "GamepadInput");

actionsController.RemoveAction(MovementActions.Move, "KeyboardInput");
// Move всё ещё зарегистрирован GamepadInput.

actionsController.RemoveAction(MovementActions.Move, "GamepadInput");
// Если других авторов нет, Move удаляется из CurrentActions.
```

**Поведение и ограничения:**

- Метод работает только после успешной инициализации.
- При невалидном `ActionId`, пустом `authorId`, отсутствии действия или отсутствии регистрации у указанного автора операция не выполняется; в соответствующих случаях выводится предупреждение.
- Удаление одного автора не затрагивает регистрации других авторов.

##### `Initialize(CoreController core)` и `Deinitialize()`

Реализации методов контракта `ICoreModule`:

```csharp
public override bool Initialize(CoreController core);
public override void Deinitialize();
```

`Initialize()` возвращает `false`, если `core` равен `null`. В противном случае сохраняет ссылку на ядро и включает модуль. Сам `ActionsController` не использует переданную ссылку для операций реестра.

`Deinitialize()` очищает ссылку на ядро и флаг инициализации, но сохраняет зарегистрированные действия.

#### Примечания по жизненному циклу

В `OnDestroy()` модуль пытается удалить себя из `CoreController`. Как и в других текущих Core-модулях, `_coreController` здесь не проверяется на `null` до вызова `RemoveCoreModule()`.

**Tags:** `#core-modules #actions #registry`

### ActionsPermissionsController

`ActionsPermissionsController` — модуль Action Permission. Он позволяет нескольким системам независимо блокировать и разблокировать одно действие.

**Исходный файл:** [`Assets/Scripts/Core/CoreModules/ActionsPermissionsController.cs`](Assets/Scripts/Core/CoreModules/ActionsPermissionsController.cs)  
**Namespace:** `Core.CoreModules`  
**Тип:** `public class ActionsPermissionsController : CoreModule`

#### Назначение и ответственность

Каждый `blockerId` представляет источник блокировки. Действие считается доступным, если для него не зарегистрировано ни одной блокировки.

Модуль хранит состояние разрешений, но сам не запускает и не останавливает игровое действие. Код, который выполняет действие, должен самостоятельно проверять `CanPerform()`.

#### Жизненный цикл

`Initialize(CoreController core)` возвращает `false`, если `core` равен `null`. В противном случае сохраняет ссылку на ядро и разрешает операции `BlockAction()` и `UnblockAction()`.

`Deinitialize()` очищает ссылку на ядро и отключает операции изменения блокировок. Набор блокировок при деинициализации не очищается.

#### Public API

##### `CanPerform(ActionId action)`

**Сигнатура:**

```csharp
public bool CanPerform(ActionId action)
```

Проверяет, зарегистрированы ли блокировки для действия.

**Параметр:** `action` — идентификатор действия.

**Возвращает:** `false`, если для действия есть хотя бы одна блокировка; иначе `true`.

**Пример:**

```csharp
if (permissions.CanPerform(MovementActions.Run))
{
    StartRunning();
}
```

**Особенности текущей реализации:**

- Метод не проверяет состояние инициализации модуля.
- Метод не проверяет `action.IsValid`.
- Для действия, отсутствующего в словаре блокировок, возвращается `true`. Поэтому до инициализации модуля или при передаче `default(ActionId)` результат также может быть `true`.
- Метод только читает состояние блокировок: он не выполняет действие и не меняет блокировки.

##### `BlockAction(ActionId action, string blockerId)`

**Сигнатура:**

```csharp
public void BlockAction(ActionId action, string blockerId)
```

Добавляет блокировку действия от имени указанного источника.

| Параметр | Тип | Описание и ограничения |
|---|---|---|
| `action` | `ActionId` | Должен иметь `IsValid == true`. |
| `blockerId` | `string` | Не может быть `null`, пустым или состоять только из пробелов. |

**Возвращает:** ничего (`void`).

**Пример — независимые причины блокировки:**

```csharp
permissions.BlockAction(MovementActions.Run, "Stamina");
permissions.BlockAction(MovementActions.Run, "Injury");
```

**Поведение и ограничения:**

- Метод работает только после успешной инициализации.
- Невалидный `ActionId` и пустой `blockerId` отклоняются с предупреждением.
- Один и тот же `blockerId` не дублируется для одного действия.
- Добавление блокировки само по себе не останавливает уже выполняющееся действие. Код действия должен отдельно проверять `CanPerform()` в подходящий момент.

##### `UnblockAction(ActionId action, string blockerId)`

**Сигнатура:**

```csharp
public void UnblockAction(ActionId action, string blockerId)
```

Снимает блокировку, принадлежащую указанному источнику.

| Параметр | Тип | Описание и ограничения |
|---|---|---|
| `action` | `ActionId` | Должен иметь `IsValid == true`. |
| `blockerId` | `string` | Идентификатор источника блокировки. Для изменения состояния должен быть непустым. |

**Возвращает:** ничего (`void`).

**Пример:**

```csharp
permissions.BlockAction(MovementActions.Run, "Stamina");
permissions.BlockAction(MovementActions.Run, "Injury");

permissions.UnblockAction(MovementActions.Run, "Stamina");
// Действие всё ещё заблокировано источником Injury.

permissions.UnblockAction(MovementActions.Run, "Injury");
// Run снова разрешён, если других блокировок нет.
```

**Поведение и ограничения:**

- Метод работает только после успешной инициализации.
- Невалидный `ActionId` отклоняется с предупреждением.
- Если `blockerId` равен `null`, пустой строке или состоит из пробелов, метод не меняет состояние.
- Если действие или указанный источник блокировки не найдены, выводится предупреждение.
- После снятия последней блокировки ключ действия удаляется из внутреннего словаря.

##### `Initialize(CoreController core)` и `Deinitialize()`

Реализации методов контракта `ICoreModule`:

```csharp
public override bool Initialize(CoreController core);
public override void Deinitialize();
```

`Initialize()` возвращает `false`, если `core` равен `null`. В противном случае сохраняет ссылку на ядро и включает модуль. `Deinitialize()` сбрасывает ссылку и флаг инициализации, но не удаляет существующие блокировки.

#### Примечания по жизненному циклу

В `OnDestroy()` модуль пытается удалить себя из `CoreController`. Текущий код не проверяет `_coreController` на `null` перед вызовом `RemoveCoreModule()`.

**Tags:** `#core-modules #actions #permissions`

---

## GameModules

В проверенном состоянии ветки `main` публичные компоненты игровых модулей в справочник пока не включены. Этот раздел зарезервирован для отдельных игровых систем и их подмодулей.

При добавлении игровых систем описывайте здесь их фактическую иерархию. Общие механизмы, предназначенные для повторного использования разными игровыми системами, следует документировать в `Core` или `CoreModules`.

**Tags:** `#game-modules`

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