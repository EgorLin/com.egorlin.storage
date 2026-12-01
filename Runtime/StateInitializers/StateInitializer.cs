namespace EgorLin.Storage.StateInitializers
{
    /// <summary>
    /// Sets valid default values for a state that has no data in the save yet.
    /// Unlike migrations, initializers never run against saved data.
    /// </summary>
    public abstract class StateInitializer<TState> where TState : struct, IState
    {
        public abstract void Initialize(ref TState state);
    }
}
