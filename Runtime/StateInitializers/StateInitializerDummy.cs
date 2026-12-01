namespace EgorLin.Storage.StateInitializers
{
    /// <summary>
    /// Default initializer used by states that do not need custom default values.
    /// </summary>
    public sealed class StateInitializerDummy<TState> : StateInitializer<TState>
        where TState : struct, IState
    {
        public override void Initialize(ref TState state)
        {
        }
    }
}
