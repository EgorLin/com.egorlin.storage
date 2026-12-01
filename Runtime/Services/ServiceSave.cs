using System.Collections.Generic;
using EgorLin.Storage.Data.Configs;
using EgorLin.Storage.Save;
using EgorLin.Storage.Serializer;
using EgorLin.Storage.StateMigrations;
using EgorLin.Storage.Storage;
using EgorLin.Storage.Time;
using Unity.Profiling;

namespace EgorLin.Storage.Services
{
	public class ServiceSave : IServiceSave
	{
		private static readonly ProfilerMarker SaveMarker = new ProfilerMarker("Storage.Save.Total");
		private static readonly ProfilerMarker StateMarker = new ProfilerMarker("Storage.Save.State");
		private static readonly ProfilerMarker DocumentMarker = new ProfilerMarker("Storage.Save.Document");
		private static readonly ProfilerMarker StorageMarker = new ProfilerMarker("Storage.Save.Set");

		private readonly ConfigSaveService _configSaveService;
		private readonly IStorage _storage;
		private readonly ISerializerSave _serializerSave;
		private readonly IProviderTime _providerTime;

		private readonly HashSet<IStateHandle> _handlersSave = new();
		
		private SaveDocument _saveDocument;
		
		private float _currentCooldown;

		public SaveDomain Domain => _configSaveService.Domain;

		public ServiceSave(ConfigSaveService configSaveService, IStorage storage, ISerializerSave serializerSave,
			IProviderTime providerTime)
		{
			_configSaveService = configSaveService;
			_storage = storage;
			_serializerSave = serializerSave;
			_providerTime = providerTime;
		}

		public void Initialize()
		{
			if (_storage.Has(_configSaveService.Key))
			{
				var rawSaveDocument = _storage.Get(_configSaveService.Key);
				_saveDocument = _serializerSave is ISerializerSaveDocument documentSerializer
					? documentSerializer.DeserializeDocument(rawSaveDocument)
					: _serializerSave.Deserialize<SaveDocument>(rawSaveDocument);
			}
			else
			{
				_saveDocument = new SaveDocument();
			}

			_saveDocument ??= new SaveDocument();
			_saveDocument.MapStates ??= new();
			_saveDocument.MapMigration ??= new();
		}

		public void Tick()
		{
			_currentCooldown += _providerTime.DeltaTick;

			if (_currentCooldown >= _configSaveService.Cooldown && _handlersSave.Count > 0)
			{
				_currentCooldown = 0f;

				SaveStates();
			}
		}

		public void Flush()
		{
			if (_saveDocument == null || _handlersSave.Count == 0)
			{
				return;
			}

			_currentCooldown = 0f;

			SaveStates();
		}

		public void Load(IStateHandle handle)
		{
			if (handle is IStateHandleWarmup warmup)
			{
				warmup.Warmup(_serializerSave);
			}

			if (_saveDocument.MapStates.TryGetValue(handle.Key, out var data))
			{
				handle.Load(_serializerSave, data);

				if (!_saveDocument.MapMigration.TryGetValue(handle.Key, out var stateMigration) || stateMigration == null)
				{
					stateMigration = new StateMigration();
				}

				if (stateMigration.Version < handle.CurrentVersion)
				{
					Migrate(handle, stateMigration);
				}
			}
			else
			{
				handle.Initialize();

				_saveDocument.MapMigration[handle.Key] = new StateMigration
				{
					Version = handle.CurrentVersion,
				};
			}
		}

		public void Save(IStateHandle handle)
		{
			_handlersSave.Add(handle);
		}

		private void SaveStates()
		{
			using (SaveMarker.Auto())
			{
				foreach (var stateHandle in _handlersSave)
				{
					using (StateMarker.Auto())
					{
						var data = stateHandle.Save(_serializerSave);

						_saveDocument.MapStates[stateHandle.Key] = data;
					}
				}

				_saveDocument.FormatVersion = SaveDocument.CurrentFormatVersion;
				_saveDocument.BinaryTimestampUtc = _providerTime.TimeNowUtc.ToBinary();

				string saveDocumentSerialized;

				using (DocumentMarker.Auto())
				{
					saveDocumentSerialized = _serializerSave is ISerializerSaveDocument documentSerializer
						? documentSerializer.SerializeDocument(_saveDocument)
						: _serializerSave.Serialize(_saveDocument);
				}

				using (StorageMarker.Auto())
				{
					_storage.Set(_configSaveService.Key, saveDocumentSerialized);
					_storage.Save();
				}

				_handlersSave.Clear();
			}
		}

		private void Migrate(IStateHandle stateHandle, StateMigration stateMigration)
		{
			stateHandle.Migrate(stateMigration);
					
			_saveDocument.MapMigration[stateHandle.Key] = stateMigration;
					
			_handlersSave.Add(stateHandle);
		}
	}
}
