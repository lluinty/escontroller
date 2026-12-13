# Framework API

Справочник публичного API фреймворка `escontroller`. Документация описывает актуальные исходники проекта.

> Проект находится в pre-alpha; API может изменяться. При расхождении документации с реализацией фактическим источником истины являются исходники.
>
> **Сверка реализации:** исходный код проверен по commit [`2d82342`](https://github.com/lluinty/escontroller/commit/2d82342262a3b318cd77e0fc21b4548647386e63) от 12 декабря 2026 года. Практические сценарии настройки и создания модулей вынесены в [туториал](docs/TUTORIAL.md).

## Содержание

- [Архитектура](#архитектура)
- [Core](#core): [CoreController](#corecontroller), [ICoreModule](#icoremodule), [CoreModule](#coremodule), [ActionId](#actionid), [MovementActions](#movementactions)
- [CoreModules](#coremodules): [CoreCheckGround](#corecheckground), [CoreActionsController](#coreactionscontroller), [CoreActionsPermissionsController](#coreactionspermissionscontroller)
- [Граница пользовательской игровой логики](#граница-пользовательской-игровой-логики)
- [Общие замечания](#общие-замечания)

## Архитектура

Публичный API фреймворка состоит из двух частей — Core и CoreModules. Игровая логика пользователя, в том числе условно называемые GameModules классы, находится за пределами фреймворка.

```text
escontroller (фреймворк)
├── Core
│   ├── CoreController
│   ├── CoreModule / ICoreModule
│   └── общие контракты и типы
└── CoreModules
    ├── CoreCheckGround
    ├── CoreActionsController
    └── CoreActionsPermissionsController

Пользовательский проект (вне фреймворка)
└── GameModules (пользовательская логика)
```

**Core** предоставляет инфраструктуру и общие контракты. **CoreModules** — подключаемые общие сервисы, наследующиеся от `CoreModule`.

**GameModules не являются частью API escontroller.** Фреймворк не определяет для них базовый класс, интерфейс, реестр или контроллер. `CoreController` не ищет, не регистрирует в качестве игровых модулей, не инициализирует, не валидирует, не проверяет готовность и не управляет жизненным циклом пользовательской игровой логики. Все эти обязанности пользователь реализует самостоятельно.

Граница интеграции — публичный API `CoreController` (реестр компонентов и коллекции CoreModules) и публичный API используемых CoreModules. Регистрация экземпляра в `CoreComponents` предоставляет только ссылку на Unity-компонент; она не превращает его в управляемый Core или GameModule.

В этом справочнике описываются только реальные публичные типы фреймворка. Примеры пользовательской интеграции приведены в [туториале](docs/TUTORIAL.md).

## Core

### CoreController

`CoreController` — центральный компонент ядра. Он предоставляет реестр общих компонентов персонажа и управляет регистрацией, инициализацией, приостановкой и уничтожением подключённых `CoreModule`.

**Исходный файл:** [`Assets/Scripts/Core/CoreController.cs`](Assets/Scripts/Core/CoreController.cs)  
**Namespace:** `Core`  
**Тип:** `public class CoreController : MonoBehaviour`  
**Зависимости:** обязательные Unity-компоненты для запуска самого `CoreController` отсутствуют.

#### Назначение и ответственность

- Хранит зарегистрированные компоненты персонажа и предоставляет типизированный доступ к ним.
- Раздельно хранит зарегистрированные и успешно инициализированные `CoreModule`.
- Управляет жизненным циклом модулей, не реализуя их игровую логику.
- Приостанавливает и восстанавливает модули без повторной инициализации.

Реестр компонентов и реестр `CoreModule` — независимые механизмы. Компоненты не проходят lifecycle-инициализацию и не должны наследоваться от `CoreModule`. `CoreController` не выполняет автоматический поиск всех компонентов персонажа: необходимые ссылки задаются через Inspector или регистрируются во время выполнения.

#### Жизненный цикл

Внутреннее состояние контроллера состоит из четырёх значений:

| Состояние | Значение |
|---|---|
| `Uninitialized` | Первая активация ядра ещё не произошла. |
| `Running` | Ядро работает; Add/Remove-запросы для `CoreModule` разрешены. |
| `Suspended` | Ядро временно выключено; регистрация и успешная инициализация модулей сохранены. |
| `Destroying` | Началось окончательное уничтожение; новые публичные операции запрещены. |

1. В `Awake()` контроллер переносит ранее сериализованную ссылку `Rigidbody` в новый реестр и очищает его от null-, destroyed- и повторных ссылок. Наличие `Rigidbody` больше не является условием запуска ядра.
2. При первом `OnEnable()` контроллер переходит из `Uninitialized` в `Running` и выполняет начальную инициализацию списка `CoreModule`.
3. При `OnDisable()` контроллер переходит в `Suspended`. Сначала сохраняется фактическое значение `module.enabled` для каждого зарегистрированного модуля, затем модули блокируются со стороны ядра. `InitializeCoreModule()` и `DeinitializeCoreModule()` не вызываются.
4. При повторном `OnEnable()` ядро снимает блокировку и восстанавливает сохранённые значения `enabled`. Уже инициализированные модули повторно не инициализируются.
5. При `OnDestroy()` контроллер переходит в `Destroying`, запрещает новые публичные запросы и деинициализирует каждый успешно инициализированный модуль не более одного раза.

Реестр компонентов не меняет содержимое при переходах `Running` / `Suspended`. Уничтоженные ссылки удаляются при следующем обращении к реестру или его API.

#### Public API

##### `CoreComponents`

**Тип:** `IReadOnlyList<Component>`. Живое read-only-представление зарегистрированных компонентов в порядке регистрации. При каждом обращении к свойству реестр очищается от null-, destroyed- и повторных ссылок. Обёртка не позволяет изменять внутренний список через cast.

~~~csharp
foreach (Component component in core.CoreComponents)
    Debug.Log(component.name);
~~~

**Пример 2 — проверить состав реестра:**

~~~csharp
if (core.CoreComponents.Count > 0)
    Debug.Log($"Registered components: {core.CoreComponents.Count}");
~~~

Компоненты регистрируются явно. Например, чтобы сделать физическое тело доступным CoreModules, добавьте его в список `Core Components` в Inspector либо вызовите `RegisterCoreComponent()`.

##### `RegisterCoreComponent(Component component)`

**Сигнатура:** `public bool RegisterCoreComponent(Component component)`. Регистрирует экземпляр Unity-компонента как общую зависимость персонажа.

**Параметры:** живой экземпляр `Component`. Null- и destroyed-ссылки не принимаются.

**Возвращает:** `true`, если компонент зарегистрирован; иначе `false`. Регистрация разрешена до первого запуска, во время работы и приостановки контроллера. Один и тот же экземпляр нельзя добавить повторно, но разные экземпляры одного типа разрешены.

**Пример 1 — регистрация во время выполнения:**

~~~csharp
Rigidbody body = GetComponent<Rigidbody>();

if (!core.RegisterCoreComponent(body))
    Debug.LogWarning("Rigidbody не удалось зарегистрировать.");
~~~

**Пример 2 — регистрация нескольких компонентов одного типа:**

~~~csharp
foreach (Rigidbody body in GetComponents<Rigidbody>())
    core.RegisterCoreComponent(body);
~~~

##### `UnregisterCoreComponent(Component component)`

**Сигнатура:** `public bool UnregisterCoreComponent(Component component)`. Удаляет экземпляр компонента из реестра, не уничтожая сам Unity-компонент.

**Параметры:** зарегистрированный живой экземпляр `Component`.

**Возвращает:** `true`, если компонент удалён; иначе `false`.

**Пример 1 — удалить компонент:**

~~~csharp
if (!core.UnregisterCoreComponent(body))
    Debug.LogWarning("Rigidbody не был зарегистрирован.");
~~~

**Пример 2 — удалить несколько компонентов одного типа:**

~~~csharp
foreach (Collider collider in core.GetCoreComponents<Collider>())
    core.UnregisterCoreComponent(collider);
~~~

##### `TryGetCoreComponent<T>(out T component)`

**Сигнатура:** `public bool TryGetCoreComponent<T>(out T component) where T : Component`. Ищет первый зарегистрированный компонент, совместимый с типом `T`. Учитывается наследование.

**Возвращает:** `true` и найденную ссылку; иначе — `false` и `null`. Если совпадений несколько, возвращается первый в порядке регистрации.

**Пример 1 — получение Rigidbody:**

~~~csharp
if (core.TryGetCoreComponent<Rigidbody>(out var body))
    body.AddForce(Vector3.up * 5f, ForceMode.Impulse);
~~~

**Пример 2 — необязательная зависимость:**

~~~csharp
if (core.TryGetCoreComponent<Animator>(out var animator))
    animator.SetTrigger("Spawn");
~~~

##### `GetCoreComponents<T>()`

**Сигнатура:** `public IReadOnlyList<T> GetCoreComponents<T>() where T : Component`. Возвращает все зарегистрированные компоненты, совместимые с типом `T`, в порядке регистрации.

**Возвращает:** read-only-снимок результатов. Изменение реестра после вызова не меняет уже возвращённый список.

**Пример 1 — получение всех Rigidbody:**

~~~csharp
IReadOnlyList<Rigidbody> bodies = core.GetCoreComponents<Rigidbody>();

foreach (Rigidbody body in bodies)
    Debug.Log(body.mass);
~~~

**Пример 2 — получение всех Collider:**

~~~csharp
IReadOnlyList<Collider> colliders = core.GetCoreComponents<Collider>();
Debug.Log($"Registered colliders: {colliders.Count}");
~~~

##### `CoreModules`

**Тип:** `IReadOnlyCollection<CoreModule>`. Живое read-only-представление всех зарегистрированных модулей. Наличие модуля в этой коллекции не означает, что его инициализация завершилась успешно.

~~~csharp
foreach (CoreModule module in core.CoreModules)
    Debug.Log(module.name);
~~~

Изменения списка, выполненные контроллером, видны через ранее полученное представление. Это не снимок: не изменяйте коллекцию во время её обхода; для итерации, в которой могут возникать операции с реестром, предварительно создайте копию.

##### `InitializedCoreModules`

**Тип:** `IReadOnlyCollection<CoreModule>`. Живое read-only-представление зарегистрированных модулей, для которых `InitializeCoreModule()` завершился с результатом `true`.

~~~csharp
foreach (CoreModule module in core.InitializedCoreModules)
    Debug.Log($"Initialized: {module.name}");
~~~

Выключенный через `module.enabled = false` модуль остаётся в этой коллекции.

##### `AddCoreModule(CoreModule coreModule)`

**Сигнатура:** `public bool AddCoreModule(CoreModule coreModule)`. Запрашивает регистрацию модуля.

**Параметры:** экземпляр `CoreModule`; null/destroyed-ссылки не принимаются.

**Возвращает:** `true`, если запрос принят; `false`, если отклонён. `true` не гарантирует успешную инициализацию или немедленное изменение коллекции: запрос может быть отложен до конца текущей синхронизации.

**Пример 1 — добавить модуль:**

~~~csharp
if (!core.AddCoreModule(coreCheckGround))
    Debug.LogWarning("Запрос на добавление CoreCheckGround отклонён.");
~~~

**Пример 2 — проверить успешную инициализацию:**

~~~csharp
bool accepted = core.AddCoreModule(coreActionsController);
bool initialized = false;

if (accepted)
{
    foreach (CoreModule module in core.InitializedCoreModules)
    {
        if (module == coreActionsController)
        {
            initialized = true;
            break;
        }
    }
}
~~~

Вызов разрешён только в состоянии `Running`. Если `InitializeCoreModule()` возвращает `false` или выбрасывает исключение, модуль удаляется из реестра; частичную очистку выполняет сама реализация метода инициализации.

##### `RemoveCoreModule(CoreModule coreModule)`

**Сигнатура:** `public bool RemoveCoreModule(CoreModule coreModule)`. Запрашивает удаление зарегистрированного модуля.

**Параметры:** модуль, который требуется отключить от ядра.

**Возвращает:** `true`, если запрос принят; `false`, если отклонён. При отложенном удалении `true` означает только принятие запроса.

**Пример 1 — удалить модуль:**

~~~csharp
if (!core.RemoveCoreModule(coreCheckGround))
    Debug.LogWarning("Запрос удаления CoreCheckGround отклонён.");
~~~

**Пример 2 — удалить модуль при завершении пользовательской системы:**

~~~csharp
private void OnDisable()
{
    if (core && coreCheckGround)
        core.RemoveCoreModule(coreCheckGround);
}
~~~

Вызов разрешён только в состоянии `Running`. Метод не уничтожает Unity-компонент и не вызывает `Destroy()`. Успешно инициализированный модуль при обработке запроса проходит `DeinitializeCoreModule()`.

#### Поведение и ограничения

- Уникальность компонентов определяется по идентичности экземпляра (`ReferenceEquals`), а не по типу. Два разных `Rigidbody` допустимы, повторная регистрация одного экземпляра — нет.
- `TryGetCoreComponent<T>()` возвращает первый подходящий экземпляр; для получения всех совпадений используйте `GetCoreComponents<T>()`.
- Реестр не выполняет автоматический поиск компонентов на GameObject и не ограничивает регистрацию компонентами того же GameObject.
- Уничтоженные Unity-компоненты удаляются при следующем обращении к реестру или его API. `CoreComponents` предоставляет живое read-only-представление, а `GetCoreComponents<T>()` возвращает отдельный снимок.
- Старое сериализованное поле `Rigidbody` переносится в реестр при `Awake()` для совместимости с существующими сценами и префабами.
- Add/Remove-запросы для `CoreModule`, поступающие во время синхронизации, помещаются в типизированную FIFO-очередь. Исключения из методов жизненного цикла логируются; ошибка одного модуля не прерывает обработку остальных.
- `OnValidate()` предупреждает о null/Missing-ссылках и повторяющихся ссылках в обеих коллекциях; runtime-синхронизация дополнительно очищает некорректные записи.

**Tags:** `#core #controller #component-registry #module-lifecycle`

### ICoreModule

`ICoreModule` — контракт инициализации и деинициализации подключаемого модуля.

**Исходный файл:** [`Assets/Scripts/Core/ICoreModule.cs`](Assets/Scripts/Core/ICoreModule.cs)  
**Namespace:** `Core`  
**Тип:** `public interface ICoreModule`

#### Public API

##### `InitializeCoreModule(CoreController coreController)`

**Сигнатура:**

```csharp
public interface ICoreModule
{
    bool InitializeCoreModule(CoreController coreController);
    void DeinitializeCoreModule();
}
```

Получает ссылку на ядро и подготавливает модуль к работе. Должен возвращать `true` только после полного успеха.

**Возвращает:**
- `true` — модуль успешно инициализирован;
- `false` — инициализация не состоялась.

Если метод возвращает `false` или выбрасывает исключение, модуль не включается в `InitializedCoreModules` и `DeinitializeCoreModule()` для этого неуспешного цикла не вызывается. Частично созданные ресурсы необходимо откатить внутри `InitializeCoreModule()` до возврата или выброса исключения.

##### `DeinitializeCoreModule()`

**Сигнатура:**

```csharp
void DeinitializeCoreModule();
```

Освобождает состояние и ресурсы успешного цикла инициализации. В штатном сценарии вызывается базовым `CoreModule` не более одного раза за цикл.

**Пример:**

```csharp
public override void DeinitializeCoreModule()
{
    _coreController = null;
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
public abstract bool InitializeCoreModule(CoreController coreController);
public abstract void DeinitializeCoreModule();
```

Базовый класс помечает модуль успешно инициализированным только после того, как `InitializeCoreModule()` вернул `true`. Если инициализация не удалась, `DeinitializeCoreModule()` не вызывается. Для успешного цикла базовый класс гарантирует не более одного вызова `DeinitializeCoreModule()`, даже если очистка инициирует повторные lifecycle-callback-и.

Для реакции на активность компонента доступны защищённые hooks:

```csharp
protected virtual void OnCoreModuleEnabled();
protected virtual void OnCoreModuleDisabled();
```

- `OnCoreModuleEnabled()` вызывается после успешной инициализации, когда компонент включён, активен в иерархии и контроллер находится в `Running`.
- `OnCoreModuleDisabled()` вызывается при выключении активного модуля, приостановке ядра или деинициализации.
- Обычное выключение компонента не вызывает `DeinitializeCoreModule()` и не удаляет модуль из `InitializedCoreModules`.

Базовый класс самостоятельно реализует Unity-callback-и `OnEnable()`, `OnDisable()` и `OnDestroy()`. Производные классы не должны объявлять методы с этими именами: иначе они могут скрыть централизованную обработку жизненного цикла. Используйте `OnCoreModuleEnabled()` и `OnCoreModuleDisabled()`.

**Пример реализации:**

```csharp
public sealed class ExampleCoreModule : CoreModule
{
    private CoreController _coreController;
    private Rigidbody _rigidbody;

    public override bool InitializeCoreModule(CoreController coreController)
    {
        if (!coreController ||
            !coreController.TryGetCoreComponent<Rigidbody>(out var rigidbody))
        {
            return false;
        }

        _coreController = coreController;
        _rigidbody = rigidbody;
        return true;
    }

    public override void DeinitializeCoreModule()
    {
        _coreController = null;
        _rigidbody = null;
    }

    protected override void OnCoreModuleEnabled()
    {
        // Включить пользовательскую активную логику.
    }

    protected override void OnCoreModuleDisabled()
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
coreActionsPermissionsController.BlockAction(MovementActions.Run, "Stamina");
coreActionsController.AddAction(MovementActions.Jump, "PlayerMovement");
```

**Tags:** `#core #action-catalog`

## CoreModules

Все перечисленные компоненты наследуются от `CoreModule`.

### CoreCheckGround

Проверяет пересечение сферы с объектами выбранных слоёв и публикует результат в `IsGrounded`.

**Исходный файл:** [`Assets/Scripts/Core/CoreModules/CoreCheckGround.cs`](Assets/Scripts/Core/CoreModules/CoreCheckGround.cs)  
**Namespace:** `Core.CoreModules`  
**Тип:** `public class CoreCheckGround : CoreModule`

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
_coreRigidbody.position +
    Vector3.up * (groundCheckRadius + groundCheckVerticalOffset)
```

Триггеры игнорируются (`QueryTriggerInteraction.Ignore`). При инициализации модуль получает первый зарегистрированный `Rigidbody` через `TryGetCoreComponent<Rigidbody>()`. Если после инициализации ссылка на физическое тело потеряна, модуль логирует ошибку и запрашивает удаление у CoreController.

#### Public API

- `bool IsGrounded { get; private set; }` — результат последней проверки; до первого FixedUpdate после инициализации значение по умолчанию `false`.
- `InitializeCoreModule(CoreController coreController)` — проверяет ненулевую маску, CoreController и наличие зарегистрированного `Rigidbody`; возвращает `false`, если обязательная зависимость отсутствует.
- `DeinitializeCoreModule()` — очищает ссылки на Rigidbody и CoreController и сбрасывает внутренний флаг инициализации.

Методы жизненного цикла обычно вызывает ядро, а не пользовательский код напрямую.

**Tags:** `#core-modules #ground-check #physics`

### CoreActionsController

Реестр зарегистрированных действий и их авторов. Одно действие может иметь несколько авторов; запись действия удаляется после удаления последнего автора.

**Исходный файл:** [`Assets/Scripts/Core/CoreModules/CoreActionsController.cs`](Assets/Scripts/Core/CoreModules/CoreActionsController.cs)  
**Namespace:** `Core.CoreModules`  
**Тип:** `public class CoreActionsController : CoreModule`

#### Public API

- `IReadOnlyCollection<ActionId> CurrentActions { get; }` — ключи зарегистрированных действий. Возвращается представление ключей внутреннего словаря, а не копия.
- `void AddAction(ActionId actionId, string authorId)` — регистрирует действие за автором.
- `void RemoveAction(ActionId actionId, string authorId)` — снимает регистрацию действия с автора; удаляет действие из реестра, когда авторов больше нет.
- `InitializeCoreModule(CoreController coreController)` / `DeinitializeCoreModule()` — методы жизненного цикла CoreModule.

Для AddAction/RemoveAction требуется успешная инициализация модуля, валидный ActionId и непустой authorId. При некорректных аргументах, неизвестном действии/авторе или вызове до инициализации операция игнорируется с предупреждением. Повторная регистрация одного автора не создаёт дубликат.

```csharp
coreActionsController.AddAction(MovementActions.Jump, "PlayerMovement");
bool registered = coreActionsController.CurrentActions.Contains(MovementActions.Jump);
coreActionsController.RemoveAction(MovementActions.Jump, "PlayerMovement");
```

`InitializeCoreModule` возвращает `false`, если `CoreController` равен `null`; в противном случае устанавливает флаг инициализации. `DeinitializeCoreModule` сбрасывает этот флаг.

**Tags:** `#core-modules #actions #registry`

### CoreActionsPermissionsController

Управляет доступностью действий с помощью идентификаторов блокировщиков. Действие разрешено, пока для него не зарегистрирован ни один блокировщик.

**Исходный файл:** [`Assets/Scripts/Core/CoreModules/CoreActionsPermissionsController.cs`](Assets/Scripts/Core/CoreModules/CoreActionsPermissionsController.cs)  
**Namespace:** `Core.CoreModules`  
**Тип:** `public class CoreActionsPermissionsController : CoreModule`

#### Public API

- `bool CanPerform(ActionId action)` — возвращает `false` для невалидного ActionId; для валидного — `true`, если нет блокировщиков. Не требует инициализации.
- `void BlockAction(ActionId action, string blockerId)` — добавляет блокировщик. Требуются успешная инициализация, валидный ActionId и непустой blockerId.
- `void UnblockAction(ActionId action, string blockerId)` — удаляет блокировщик; когда блокировщиков не остаётся, действие становится доступным.
- `InitializeCoreModule(CoreController coreController)` / `DeinitializeCoreModule()` — методы жизненного цикла CoreModule.

Повторная блокировка одним blockerId не создаёт дубликат. Некорректные аргументы, неизвестный блокировщик или вызов Block/Unblock до инициализации приводят к предупреждению; методы ничего не возвращают. Текущая реализация не очищает словарь блокировок при DeinitializeCoreModule.

```csharp
coreActionsPermissionsController.BlockAction(MovementActions.Jump, "Stamina");

if (coreActionsPermissionsController.CanPerform(MovementActions.Jump))
    Debug.Log("Jump is allowed");

coreActionsPermissionsController.UnblockAction(MovementActions.Jump, "Stamina");
```

**Tags:** `#core-modules #actions #permissions`

## Граница пользовательской игровой логики

Пользовательские GameModules не входят в состав фреймворка и не относятся к его публичному API. В текущем контракте отсутствуют `GameModule`, `IGameModule`, `GameModulesController`, API регистрации, lifecycle hooks или сервисы проверки игровых модулей.

Пользователь самостоятельно выбирает устройство игровой логики и реализует её жизненный цикл, поиск и проверку зависимостей, обработку ошибок, включение и выключение, а также удаление. Игровой код может использовать публичный API `CoreController` и CoreModules, но Core не знает о существовании пользовательских GameModules и не выполняет для них никаких действий.

См. [практический туториал](docs/TUTORIAL.md) для примера пользовательского компонента, который самостоятельно получает ссылки на `CoreController` и нужные CoreModules.

## Общие замечания

- Для подключения через `CoreController` модуль должен наследоваться от `CoreModule`. Произвольный `MonoBehaviour`, который только реализует `ICoreModule`, штатными методами `AddCoreModule()` и `RemoveCoreModule()` не принимается.
- `CoreModules` показывает компоненты из списка ядра, а `InitializedCoreModules` — только те, чья инициализация завершилась успешно.
- `InitializeCoreModule()` должен возвращать `true` только после успешной подготовки модуля. При `false` или исключении `DeinitializeCoreModule()` не вызывается; частичную очистку выполняет сам модуль.
- `DeinitializeCoreModule()` вызывается только для успешно инициализированного цикла и не более одного раза.
- `CoreActionsController` отвечает за регистрацию действий и авторов. `CoreActionsPermissionsController` отвечает за блокировки выполнения. Это независимые модули.
- `ActionId` можно создать через `default`, несмотря на проверки в конструкторе. Перед регистрацией и блокировкой проверяйте `IsValid`.
- `CoreCheckGround.IsGrounded` обновляется в `FixedUpdate()`, поэтому в других методах Unity читается результат последней выполненной физической проверки.
- Уничтожением модулей занимается базовый `CoreModule`; встроенным производным модулям не требуется вручную вызывать `RemoveCoreModule()` из `OnDestroy()`.

---

*Документ описывает реализованный API на указанном коммите. Пользовательская игровая логика (GameModules) находится за пределами фреймворка: её реализацию и lifecycle полностью определяет пользователь; см. [практический туториал](docs/TUTORIAL.md).*
