using UnityEngine;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Core
{
    public class CoreController : MonoBehaviour
    {
        //Core Modules
        [SerializeField] private List<CoreModule> coreModules = new List<CoreModule>();
        private List<CoreModule> _initializedCoreModules = new List<CoreModule>();
        public IReadOnlyCollection<CoreModule> CoreModules => coreModules;
        public IReadOnlyCollection<CoreModule> InitializedCoreModules => _initializedCoreModules;


        private bool _isInitializing;

        //Rigidbody
        [SerializeField] private Rigidbody rigidbody;
        public Rigidbody CoreRigidbody => rigidbody;


        #region Unity Methods

        private void Awake()
        {
            if (GetComponents())
            {
                InitializeCoreModules();
            }
            else
            {
                Debug.LogError
                    ("Не удалось получить необходимые компоненты. Попробуйте добавить их вручную");
            }
        }

        private void OnValidate()
        {
            // Метод OnValidate не гарантирует, что невалидные модули будут автоматически отсеяны.
            // Данный метод выводит только предупреждения о невалидных модулях.
            var processedModules = new HashSet<CoreModule>();
            foreach (var module in coreModules)
            {
                if (!module)
                {
                    Debug.LogWarning($"Модуль {module} является невалидным, пожалуйста удалите его самостоятельно.");
                }
                
                if(!processedModules.Add(module))
                {
                    Debug.LogWarning($"Найден повторяющийся модуль {module}");
                    return;
                }
            }
        }

        #endregion


        #region Modules Initialization

        private void InitializeCoreModules()
        {
            if (_isInitializing)
            {
                return;
            }

            try
            {
                _isInitializing = true;

                var processedModules = new HashSet<CoreModule>();
                var modulesToRemove = new List<CoreModule>();
                var initializedModulesToRemove = new List<CoreModule>();

                //Инициализация модулей.
                foreach (var module in coreModules)
                {
                    if (module != null)
                    {
                        if (!processedModules.Add(module))
                        {
                            Debug.LogWarning
                                ($"Обнаружена повторная ссылка на модуль {module}, удалите её самостоятельно");
                            continue;
                        }

                        if (!_initializedCoreModules.Contains(module))
                        {
                            if (!TryInitializeCoreModule(module))
                            {
                                modulesToRemove.Add(module);
                                TryDeinitializeCoreModule(module);
                            }
                        }
                    }
                    else
                    {
                        Debug.LogWarning($"{module} имеет значение null, поэтому не может быть инициализирован.");
                        modulesToRemove.Add(module);
                    }
                }

                //Деинициализация и удаление уже неиспользуемых модулей.
                foreach (var module in _initializedCoreModules)
                {
                    if (module != null)
                    {
                        if (!coreModules.Contains(module))
                        {
                            Debug.Log
                            ($"{module} находиться в _initializedCoreModules, но не найден в coreModules" +
                             $", следовательно будет удалён.");
                            initializedModulesToRemove.Add(module);
                            TryDeinitializeCoreModule(module);
                        }
                    }
                    else
                    {
                        Debug.LogWarning
                            ($"Модуль внутри _initializedCoreModules имеет значение null, поэтому будет удалён.");
                        initializedModulesToRemove.Add(module);
                    }
                }

                //Добавление/удаление модулей нужнающихся в этом после инициализации.
                while (_moduleOperations.TryDequeue(out var operation))
                {
                    var module = operation.Module;
                    if (!module) continue;
                    if (operation.IsAdd)
                    {
                        if (coreModules.Contains(module)) continue;
                        coreModules.Add(module);
                        if (TryInitializeCoreModule(module))
                        {
                            return;
                        }

                        Debug.LogWarning($"Не удалось инициализировать модуль {module}");
                        TryDeinitializeCoreModule(module);
                        coreModules.Remove(module);
                    }
                    else
                    {
                        if (!coreModules.Remove(module)) continue;
                        if (!_initializedCoreModules.Remove(module)) return;

                        TryDeinitializeCoreModule(module);
                    }
                }

                coreModules.RemoveAll(modulesToRemove.Contains);
                _initializedCoreModules.RemoveAll(initializedModulesToRemove.Contains);
            }

            finally
            {
                _isInitializing = false;
            }
        }

        private bool TryInitializeCoreModule(CoreModule module)
        {
            try
            {
                if (module.Initialize(this))
                {
                    _initializedCoreModules.Add(module);
                    return true;
                }

                Debug.LogWarning
                    ($"Не удалось инициализировать модуль {module}");
                return false;
            }
            catch (System.Exception exception)
            {
                Debug.LogError
                    ($"При попытке инициализации модуль {module} выкинул исключение {exception}");
                return false;
            }
        }

        private void TryDeinitializeCoreModule(CoreModule module)
        {
            try
            {
                module.Deinitialize();
            }
            catch (System.Exception exception)
            {
                Debug.LogError($"При попытке деинициализации модуль {module} выкинул исключение {exception}");
            }
        }

        #endregion


        #region Public Modueles API

        private readonly Queue<(bool IsAdd, CoreModule Module)> _moduleOperations = new(); // Remove - false, Add - true

        public void AddCoreModule(CoreModule module)
        {
            if (!module)
            {
                Debug.LogWarning
                    ($"{module} не может быть добавлен, так как имеет значение null");
                return;
            }

            if (coreModules.Contains(module) || _moduleOperations.Contains((true, module)))
            {
                Debug.LogWarning($"Не может быть добавлен тк уже существует или ожидает инициализации.");
                return;
            }

            if (_isInitializing)
            {
                _moduleOperations.Enqueue((true, module));
                return;
            }

            coreModules.Add(module);
            InitializeCoreModules();
        }

        public bool RemoveCoreModule(CoreModule module)
        {
            if (!module)
            {
                Debug.LogWarning
                    ($"{module} не может быть удалён, так имеет значение null");
                return false;
            }

            if (_isInitializing)
            {
                _moduleOperations.Enqueue((false, module));

                return true;
            }

            if (!coreModules.Contains(module))
            {
                Debug.LogWarning
                    ($"{module} не может быть удалён, так как не найден в списке coreModules");
                return false;
            }

            coreModules.Remove(module);
            InitializeCoreModules();
            return true;
        }

        #endregion


        private bool GetComponents()
        {
            //Rigidbody
            if (rigidbody == null)
            {
                rigidbody = GetComponent<Rigidbody>();
                if (rigidbody == null)
                {
                    Debug.LogError("Rigidbody component not found on CoreController. Please, add ir manually.");
                    enabled = false;
                    return false;
                }
            }

            return true;
        }
    }
}