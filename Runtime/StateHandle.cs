using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using EgorLin.Storage.Save;
using EgorLin.Storage.Serializer;
using EgorLin.Storage.Services;
using EgorLin.Storage.StateInitializers;
using EgorLin.Storage.StateMigrations;

namespace EgorLin.Storage
{
    public sealed class StateHandle<TState> : IStateHandle, IStateHandleWarmup where TState : struct, IState
    {
        private readonly ISchedulerSave _schedulerSave;

        private TState _value;
        private StateAttribute _attribute;
        private List<Migration<TState>> _migrationSteps;
        private readonly List<StateInitializer<TState>> _initializers;

        private StateAttribute StateAttribute  => _attribute ??= typeof(TState).GetCustomAttribute<StateAttribute>();

        public SaveDomain Domain => StateAttribute.Domain;
        public int CurrentVersion => StateAttribute.Version;
        public string Key => StateAttribute.Key;
        
        public Type StateType => typeof(TState);

        private bool _isLoaded;

        public StateHandle(ISchedulerSave schedulerSave, IEnumerable<Migration<TState>> migrationSteps,
            IEnumerable<StateInitializer<TState>> initializers)
        {
            _schedulerSave = schedulerSave;
            _migrationSteps = GetMigrationSteps(migrationSteps);
            _initializers = new List<StateInitializer<TState>>(initializers);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal void EnsureLoaded()
        {
            if (!_isLoaded)
            {
                Load();
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal ref readonly TState GetReadonlyRef()
        {
            EnsureLoaded();

            return ref _value;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal ref TState GetWriteRef()
        {
            EnsureLoaded();

            return ref _value;
        }

        public string Save(ISerializerSave serializer)
        {
            EnsureLoaded();

            return serializer.Serialize(_value);
        }

        public void Warmup(ISerializerSave serializer)
        {
            if (serializer is ISerializerSaveWarmup warmup)
            {
                warmup.Warmup(typeof(TState));
            }
        }

        public void Load(ISerializerSave serializer, string value)
        {
            var deserializedValue = serializer.Deserialize<TState>(value);

            _value = deserializedValue;
        }

        internal void MarkDirty()
        {
            _schedulerSave.Save(this);
        }

        public void Initialize()
        {
            foreach (var initializer in _initializers)
            {
                initializer.Initialize(ref _value);
            }
        }

        public void Migrate(StateMigration stateMigration)
        {
            var version = stateMigration.Version;

            foreach (var migrationStep in _migrationSteps)
            {
                if (version < migrationStep.Version)
                {
                    migrationStep.Migrate(ref _value);
                    version = migrationStep.Version;
                }
            }

            stateMigration.Version = System.Math.Max(version, CurrentVersion);
        }

        private void Load()
        {
            _schedulerSave.Load(this);

            _isLoaded = true;
        }

        private List<Migration<TState>> GetMigrationSteps(IEnumerable<Migration<TState>> migrationSteps)
        {
            var steps = new List<Migration<TState>>(migrationSteps);

            for (var i = 1; i < steps.Count; i++)
            {
                var current = steps[i];
                var j = i - 1;
                while (j >= 0 && steps[j].Version > current.Version)
                {
                    steps[j + 1] = steps[j];
                    j--;
                }
                steps[j + 1] = current;
            }

            return steps;
        }
    }
}
