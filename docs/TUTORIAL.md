# Практический туториал escontroller

Этот документ показывает, как собрать рабочую конфигурацию на основе текущего API проекта: настроить ядро персонажа, подключить компоненты, написать собственный модуль ядра и добавить игровую логику поверх него.

> **Статус API:** примеры сверены с исходным кодом commit [`2d82342`](https://github.com/lluinty/escontroller/commit/2d82342262a3b318cd77e0fc21b4548647386e63). Проект находится на стадии pre-alpha.

## 1. Как устроена система

В текущей версии необходимо различать API фреймворка и игровую логику пользовательского проекта:

- **Core** — инфраструктура. `CoreController` ведёт реестр общих компонентов и управляет жизненным циклом только тех модулей, которые наследуются от `CoreModule`.
- **CoreModules** — реализованные в составе фреймворка общие сервисы, наследующиеся от `CoreModule`. Примеры: проверка земли, реестр действий и управление блокировками действий.
- **GameModules** — условное название игровой логики, которую пользователь самостоятельно проектирует и реализует в своём проекте. Это не встроенная подсистема фреймворка.

### Что Core делает и чего не делает

`CoreController` предоставляет публичный API для регистрации и получения обычных компонентов, а также для добавления и удаления `CoreModule`. Он не знает о пользовательских GameModules и не пытается их обнаруживать.

Фреймворк **не** предоставляет для GameModules базовый класс, интерфейс, отдельный контроллер, реестр, фабрику или методы регистрации. Core не создаёт, не инициализирует, не валидирует, не проверяет готовность и не управляет включением, выключением или уничтожением игровых модулей. Он также не проверяет связи между игровыми модулями и их подмодулями.

Все эти решения принимает пользователь. Он самостоятельно:
- выбирает, какие собственные классы считать игровыми модулями и как их организовать;
- определяет способ создания, хранения и связывания этих объектов;
- получает ссылки на `CoreController` и необходимые CoreModules;
- проверяет наличие и готовность зависимостей;
- задаёт порядок инициализации, включения, выключения и очистки;
- обрабатывает ошибки, повторную инициализацию и изменение зависимостей.

GameModule может быть обычным `MonoBehaviour`, обычным C#-классом или частью другой архитектуры. Наследоваться от `CoreModule` не нужно: этот класс предназначен только для модулей, lifecycle которых действительно должен контролировать `CoreController`.

Даже если пользователь передаст игровой `MonoBehaviour` в `RegisterCoreComponent()`, Core сохранит только ссылку на компонент. Это не регистрирует его как GameModule и не включает в lifecycle `CoreModule`.

Далее показан один из возможных вариантов — пользовательский `MonoBehaviour`, который самостоятельно получает нужные зависимости через публичные коллекции и методы API фреймворка. Это пример пользовательского кода, а не встроенная реализация GameModules.

## 2. Подготовка объекта персонажа

Откройте проект в Unity и создайте объект персонажа, например `Player`.

Добавьте на него:

1. `Rigidbody` — физическое тело персонажа.
2. `CoreController` — центральный компонент ядра.
3. `CoreCheckGround` — проверка контакта с землёй.
4. `CoreActionsController` — реестр доступных действий и их авторов.
5. `CoreActionsPermissionsController` — управление блокировками действий.

В простом проекте все компоненты можно разместить на одном GameObject. Это не обязательное ограничение: реестр `CoreController` может хранить ссылки и на компоненты с других GameObject.

### Настройка CoreController в Inspector

У `CoreController` есть два сериализованных списка:

- **Core Modules** — добавьте сюда компоненты `CoreCheckGround`, `CoreActionsController` и `CoreActionsPermissionsController`.
- **Core Components** — добавьте сюда компонент `Rigidbody`.

Не путайте эти списки. В `Core Modules` находятся только компоненты, унаследованные от `CoreModule`. В `Core Components` находятся обычные Unity-компоненты, которые другие модули смогут запрашивать как зависимости.

### Настройка проверки земли

У `CoreCheckGround` настройте:

- `Ground Check Radius` — радиус проверочной сферы;
- `Ground Check Vertical Offset` — дополнительное вертикальное смещение;
- `Ground Check Mask` — слои, которые считаются землёй.

Маска не должна быть пустой. Если `Ground Check Mask` равна нулю или `Rigidbody` не зарегистрирован в `Core Components`, инициализация `CoreCheckGround` завершится неудачно.

При активации `CoreController` автоматически инициализирует модули из списка `Core Modules`. Успешные модули окажутся в `InitializedCoreModules`.

## 3. Подключение компонентов к ядру

Реестр компонентов нужен для зависимостей, которые должны быть доступны нескольким CoreModules или игровым компонентам.

### Вариант A: через Inspector

Перетащите нужный компонент в список **Core Components** у `CoreController`. Это наиболее простой вариант для постоянных зависимостей персонажа.

### Вариант B: во время выполнения

Вызовите `RegisterCoreComponent()` на экземпляре `CoreController`:

```csharp
using Core;
using UnityEngine;

public sealed class RegisterPlayerComponents : MonoBehaviour
{
    [SerializeField] private CoreController coreController;

    private void Awake()
    {
        if (!coreController)
        {
            Debug.LogError("CoreController не назначен.", this);
            return;
        }

        Rigidbody body = GetComponent<Rigidbody>();

        if (!body)
        {
            Debug.LogError("На объекте отсутствует Rigidbody.", this);
            return;
        }

        if (!coreController.RegisterCoreComponent(body))
            Debug.LogWarning("Rigidbody уже зарегистрирован или регистрация отклонена.", this);
    }
}
```

Используйте один способ регистрации для одной и той же ссылки. Если компонент уже добавлен в Inspector, повторный вызов для того же экземпляра вернёт `false`.

Чтобы получить зависимость, используйте:

```csharp
if (coreController.TryGetCoreComponent<Rigidbody>(out var body))
{
    body.AddForce(Vector3.up * 3f, ForceMode.Impulse);
}
```

`TryGetCoreComponent<T>()` возвращает первый подходящий зарегистрированный компонент. Чтобы получить все компоненты подходящего типа, используйте `GetCoreComponents<T>()`. Этот метод возвращает read-only-снимок списка.

Чтобы удалить ссылку из реестра, вызовите `UnregisterCoreComponent(component)`. Метод не уничтожает сам Unity-компонент.

## 4. Создание собственного CoreModule

CoreModule подходит для общей функциональности, которая должна быть доступна разным игровым системам: проверки состояния, работы с физикой, общих данных и других сервисов.

Создадим модуль, который использует локальный `Animator` и общий `Rigidbody`.

Создайте файл `CoreAnimationModule.cs`:

```csharp
using Core;
using UnityEngine;

[RequireComponent(typeof(Animator))]
public sealed class CoreAnimationModule : CoreModule
{
    private Animator _animator;
    private Rigidbody _rigidbody;

    public override bool InitializeCoreModule(CoreController coreController)
    {
        if (!coreController)
            return false;

        // Animator находится на том же GameObject, что и этот модуль.
        Animator animator = GetComponent<Animator>();

        // Rigidbody запрашивается из общего реестра ядра.
        if (!animator ||
            !coreController.TryGetCoreComponent<Rigidbody>(out var rigidbody))
        {
            return false;
        }

        _animator = animator;
        _rigidbody = rigidbody;
        return true;
    }

    public override void DeinitializeCoreModule()
    {
        // Очистка ссылок, сохранённых во время инициализации.
        _animator = null;
        _rigidbody = null;
    }

    public void SetMovementSpeed(float speed)
    {
        if (_animator)
            _animator.SetFloat("Speed", speed);
    }

    public void AddImpulse(Vector3 force)
    {
        if (_rigidbody)
            _rigidbody.AddForce(force, ForceMode.Impulse);
    }

    protected override void OnCoreModuleEnabled()
    {
        // Здесь можно возобновить подписки или активную логику модуля.
    }

    protected override void OnCoreModuleDisabled()
    {
        // Здесь можно остановить активную логику, не очищая весь модуль.
    }
}
```

### Как подключить модуль

1. Добавьте `CoreAnimationModule` на GameObject с персонажем.
2. Убедитесь, что на этом объекте есть `Animator`. Атрибут `RequireComponent` попросит Unity добавить его автоматически.
3. Убедитесь, что `Rigidbody` зарегистрирован в списке `Core Components` у `CoreController`.
4. Перетащите `CoreAnimationModule` в список **Core Modules** у `CoreController`.

После этого контроллер вызовет `InitializeCoreModule()`. Возвращайте `true` только если все обязательные зависимости найдены и модуль готов к работе. Если метод возвращает `false` или выбрасывает исключение, модуль не считается инициализированным, а `DeinitializeCoreModule()` для неуспешной попытки не вызывается. Поэтому частично выполненную подготовку нужно откатить внутри самого `InitializeCoreModule()`.

## 5. Как получать компоненты внутри модуля

Используйте два подхода в зависимости от назначения зависимости.

**Локальный компонент** — часть того же GameObject, что и ваш модуль. Получайте его через `GetComponent<T>()` или сериализованную ссылку:

```csharp
private Animator _animator;

public override bool InitializeCoreModule(CoreController coreController)
{
    _animator = GetComponent<Animator>();
    return _animator != null;
}
```

**Общая зависимость персонажа** — компонент, который должен быть доступен разным модулям. Зарегистрируйте его в `CoreController` и получайте через `TryGetCoreComponent<T>()`:

```csharp
private Rigidbody _rigidbody;

public override bool InitializeCoreModule(CoreController coreController)
{
    if (!coreController ||
        !coreController.TryGetCoreComponent<Rigidbody>(out var rigidbody))
    {
        return false;
    }

    _rigidbody = rigidbody;
    return true;
}
```

Не рассчитывайте, что `CoreController` автоматически найдёт все компоненты на объекте. В реестр попадают только ссылки, явно заданные в Inspector или зарегистрированные через `RegisterCoreComponent()`.

## 6. Добавление и удаление CoreModule во время выполнения

Когда `CoreController` находится в состоянии `Running`, модуль можно добавить или удалить из кода:

```csharp
if (!coreController.AddCoreModule(runtimeModule))
    Debug.LogWarning("Запрос на добавление модуля отклонён.", this);

// Позже:
if (!coreController.RemoveCoreModule(runtimeModule))
    Debug.LogWarning("Запрос на удаление модуля отклонён.", this);
```

Важные особенности:

- `AddCoreModule()` и `RemoveCoreModule()` работают только в состоянии `Running`. Во время приостановки ядра запрос будет отклонён.
- Возвращаемое значение `true` означает, что запрос принят, а не обязательно что модуль успешно инициализирован.
- Во время внутренней синхронизации запросы помещаются в FIFO-очередь и выполняются после завершения текущей операции.
- Проверяйте фактическое состояние через `InitializedCoreModules` после обработки запроса.
- `RemoveCoreModule()` деинициализирует модуль и отсоединяет его от ядра, но не уничтожает Unity-компонент.

При добавлении модулей через Inspector эти методы вручную вызывать не нужно.

## 7. Создание игрового модуля

В этом примере игровой модуль реализуется пользователем как обычный `MonoBehaviour`. Вы можете выбрать другой способ организации: фреймворк не требует определённого базового класса или интерфейса.

Компонент будет использовать три реализованных элемента:

- зарегистрированный `Rigidbody` из `CoreComponents`;
- `CoreCheckGround` для проверки нахождения на земле;
- `CoreActionsPermissionsController` для проверки, разрешён ли прыжок.

Создайте файл `PlayerJumpGameModule.cs` в своём игровом проекте:

```csharp
using Core;
using Core.CoreModules;
using UnityEngine;

public sealed class PlayerJumpGameModule : MonoBehaviour
{
    [SerializeField] private CoreController coreController;
    [SerializeField, Min(0f)] private float jumpImpulse = 6f;

    private Rigidbody _rigidbody;
    private CoreCheckGround _groundCheck;
    private CoreActionsPermissionsController _permissions;
    private bool _isReady;

    private void Start()
    {
        // Это пользовательская проверка зависимостей.
        // CoreController не выполняет её за игровой компонент.
        if (!coreController)
        {
            Debug.LogError("CoreController не назначен.", this);
            enabled = false;
            return;
        }

        if (!coreController.TryGetCoreComponent<Rigidbody>(out _rigidbody))
        {
            Debug.LogError("В CoreController не зарегистрирован Rigidbody.", this);
            enabled = false;
            return;
        }

        _groundCheck = FindInitializedCoreModule<CoreCheckGround>(coreController);
        _permissions = FindInitializedCoreModule<CoreActionsPermissionsController>(coreController);

        if (!_groundCheck || !_permissions)
        {
            Debug.LogError(
                "CoreCheckGround или CoreActionsPermissionsController не инициализирован.",
                this);
            enabled = false;
            return;
        }

        _isReady = true;
    }

    // Пользователь сам решает, когда и откуда вызывать этот метод.
    // Например, его можно связать с событием прыжка своей системы ввода.
    public bool TryJump()
    {
        if (!_isReady ||
            !_rigidbody ||
            !_groundCheck ||
            !_permissions)
        {
            return false;
        }

        if (!_groundCheck.IsGrounded ||
            !_permissions.CanPerform(MovementActions.Jump))
        {
            return false;
        }

        _rigidbody.AddForce(Vector3.up * jumpImpulse, ForceMode.Impulse);
        return true;
    }

    // Это вспомогательный метод самого пользовательского компонента.
    // В API escontroller отдельного GetGameModule или GameModules registry нет.
    private static T FindInitializedCoreModule<T>(CoreController controller)
        where T : CoreModule
    {
        foreach (CoreModule module in controller.InitializedCoreModules)
        {
            if (module is T typedModule)
                return typedModule;
        }

        return null;
    }
}
```

### Подключение пользовательского игрового компонента

1. Добавьте `PlayerJumpGameModule` на GameObject персонажа.
2. В поле `Core Controller` перетащите объект с `CoreController`.
3. Убедитесь, что `Rigidbody` зарегистрирован, а два требуемых CoreModules успешно инициализированы.
4. Подключите `TryJump()` к событию нажатия кнопки прыжка в вашей системе ввода.

Этот компонент **не** добавляется в список **Core Modules** и не передаётся в `AddCoreModule()`. Это ваш собственный игровой компонент, управляемый обычным Unity lifecycle. Если игровая архитектура требует отдельного менеджера или базового класса — реализуйте их в своём проекте.

Метод `Start()` в примере самостоятельно проверяет и получает зависимости. Core не вызывает этот метод специально и не проверяет его результат. Поля `_isReady`, `_groundCheck`, `_permissions` и вся логика обработки ошибок также принадлежат пользовательскому компоненту.

В примере зависимости ищутся один раз при старте. Если ваш проект разрешает добавление и удаление CoreModules во время выполнения, вы должны самостоятельно определить, когда повторно получать ссылки и что делать при исчезновении зависимости. Публичный API `CoreController` не управляет готовностью и lifecycle GameModules.

## 8. Использование реестра действий и блокировок

`CoreActionsController` и `CoreActionsPermissionsController` решают разные задачи.

**Реестр действий** хранит идентификаторы действий и авторов, которые объявили поддержку этих действий:

```csharp
_actionsController.AddAction(
    MovementActions.Jump,
    "PlayerJumpGameModule");
```

Когда игровой компонент перестаёт предоставлять действие, удалите регистрацию того же автора:

```csharp
_actionsController.RemoveAction(
    MovementActions.Jump,
    "PlayerJumpGameModule");
```

**Контроллер разрешений** хранит блокировщики. Например, система выносливости может временно запретить бег:

```csharp
_permissionsController.BlockAction(
    MovementActions.Run,
    "Stamina");
```

Когда ограничение больше не действует, удалите именно этот блокировщик:

```csharp
_permissionsController.UnblockAction(
    MovementActions.Run,
    "Stamina");
```

Действие доступно, когда для него не осталось блокировщиков. Идентификаторы автора и блокировщика должны быть непустыми и устойчивыми: используйте одинаковую строку для парных вызовов Add/Remove и Block/Unblock. Повторное добавление того же автора или блокировщика не создаёт дубликат.

## 9. Жизненный цикл и типичные ошибки

### Правила CoreModule

- `InitializeCoreModule()` вызывается контроллером. Не вызывайте его вручную для подключённого модуля.
- Возвращайте `true` только после успешной подготовки всех обязательных зависимостей.
- Если инициализация не удалась, самостоятельно очистите частично подготовленное состояние: `DeinitializeCoreModule()` в этом случае не вызывается.
- `DeinitializeCoreModule()` освобождает состояние успешного цикла и вызывается базовым классом не более одного раза за этот цикл.
- Для реакции на активацию используйте `OnCoreModuleEnabled()` и `OnCoreModuleDisabled()`.
- Не объявляйте собственные Unity-callback-и `OnEnable()`, `OnDisable()` или `OnDestroy()` в наследнике `CoreModule`: их обработку централизует базовый класс.
- Простое выключение компонента не равно деинициализации. Модуль может остаться в `InitializedCoreModules`, даже если его `enabled` равен `false`.

### Правила пользовательских GameModules

Пользовательский игровой модуль не имеет специального статуса для Core. Его методы `Awake`, `Start`, `OnEnable`, `OnDisable` и `OnDestroy`, а также собственные методы инициализации и проверки вызываются и реализуются по правилам выбранной пользователем архитектуры.

Core не:
- ищет игровые модули на объектах сцены;
- проверяет их типы, поля, связи и зависимости;
- вызывает их методы инициализации или валидации;
- определяет, готов ли игровой модуль к работе;
- включает, выключает, удаляет или освобождает пользовательские игровые модули.

Если пользовательский компонент хранится в `CoreComponents`, это только ссылка на обычный Unity-компонент. Управление его жизненным циклом не передаётся `CoreController`.

Весь код создания, проверки зависимостей, обработки ошибок и завершения игровой логики должен находиться в пользовательском проекте. Для интеграции с фреймворком используйте только реально существующий публичный API `CoreController` и нужных CoreModules.

### Частые причины неработающей инициализации

| Проблема | Что проверить |
|---|---|
| `CoreCheckGround` не инициализируется | Зарегистрирован ли `Rigidbody`, назначена ли ненулевая `Ground Check Mask`. |
| Собственный CoreModule возвращает `false` | Все ли обязательные локальные и общие компоненты доступны на момент инициализации. |
| Модуль не добавляется во время выполнения | Активен ли `CoreController` и находится ли он в состоянии `Running`. |
| GameModule не находит CoreModule | Добавлен ли модуль в `Core Modules` и присутствует ли он в `InitializedCoreModules`. |
| Действие всегда заблокировано | Удаляются ли все блокировщики через соответствующие вызовы `UnblockAction()`. |
| Повторная регистрация компонента возвращает `false` | Не добавлена ли уже эта же ссылка через Inspector или код. |

## 10. Что читать дальше

- [Справочник Framework API](../Framework%20API.md) — точные сигнатуры, ограничения и поведение каждого публичного типа.
- [CoreController](../Assets/Scripts/Core/CoreController.cs) — реализация реестра компонентов и управления CoreModules.
- [CoreModule](../Assets/Scripts/Core/CoreModule.cs) — централизованная реализация lifecycle-хуков.
- [CoreCheckGround](../Assets/Scripts/Core/CoreModules/CoreCheckGround.cs) — пример готового CoreModule.
- [CoreActionsController](../Assets/Scripts/Core/CoreModules/CoreActionsController.cs) и [CoreActionsPermissionsController](../Assets/Scripts/Core/CoreModules/CoreActionsPermissionsController.cs) — работа с идентификаторами действий и блокировками.
