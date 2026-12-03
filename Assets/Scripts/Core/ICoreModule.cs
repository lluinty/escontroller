namespace Core
{
    /// <summary>
    /// Describes the initialization and cleanup contract implemented by a CoreModule.
    /// </summary>
    public interface ICoreModule
    {
        /// <summary>
        /// Prepares the module for use by the specified controller.
        /// Return true only after initialization has fully succeeded.
        /// </summary>
        /// <remarks>
        /// If initialization returns false or throws, the implementation is responsible
        /// for rolling back any resources it created. DeinitializeCoreModule is called only after
        /// a successful initialization.
        /// </remarks>
        bool InitializeCoreModule(CoreController coreController);

        /// <summary>
        /// Releases resources belonging to a successful initialization lifecycle.
        /// CoreModule invokes this at most once for that lifecycle.
        /// </summary>
        void DeinitializeCoreModule();
    }
}
