# Storage

State and save management for Unity: struct-based states, one JSON document per
save domain, and writes limited to the states that changed and coalesced on a
cooldown.

## Features

- Struct states declared with a single attribute.
- Zero-copy read-only and read-write views.
- Versioned states with ordered migrations.
- Initializers for states that are not in the save yet.
- Independent save domains, each with its own storage, key and cooldown.
- Change tracking: untouched states are never re-serialized.
- Readable JSON documents and custom storage backends.
- Unity Profiler markers for every save stage.

## Requirements

| Component | Purpose |
| --- | --- |
| Unity 6000.3+ | version from `package.json` |
| `com.unity.nuget.newtonsoft-json` 3.2.2 | official Unity package, Newtonsoft.Json 13.0.2 |
| `com.egorlin.disolated` | optional, only for the DI integration |

## Installation

The minimal setup needs only the package and Newtonsoft:

```json
{
  "dependencies": {
    "com.egorlin.storage": "https://github.com/egorlin/com.egorlin.storage.git#1.2.0",
    "com.unity.nuget.newtonsoft-json": "3.2.2"
  }
}
```

## Quick start

### 1. State

```csharp
using EgorLin.Storage;
using EgorLin.Storage.Save;

[State(SaveDomain.Persistent, "Wallet", version: 1)]
public struct WalletState : IState
{
    public int Coins;
    public int Level;
}
```

The attribute sets the save domain, the key inside the document and the current
schema version.

### 2. Defaults

```csharp
using EgorLin.Storage.StateInitializers;

public sealed class WalletInitializer : StateInitializer<WalletState>
{
    public override void Initialize(ref WalletState state)
    {
        state.Coins = 100;
        state.Level = 1;
    }
}
```

An initializer runs only when the state is not in the save yet. Without one the
struct default is kept.

### 3. Migration

```csharp
using EgorLin.Storage.StateMigrations;

public sealed class WalletMigrationV2 : Migration<WalletState>
{
    public override int Version => 2;

    public override void Migrate(ref WalletState state)
    {
        state.Coins *= 10;
    }
}
```

Migrations run only against saved data, initializers only for missing states.

### 4. Manual wiring

```csharp
var serializer = new SerializerSaveJson();
var storage = new StoragePlayerPrefs();
var timeProvider = new ProviderTime(); // your IProviderTime implementation

var persistent = new ServiceSave(
    new ConfigSaveService(SaveDomain.Persistent, 30f, "save.persistent"),
    storage,
    serializer,
    timeProvider);

var saveController = new ControllerSave(new IServiceSave[] { persistent });

saveController.Initialize();

var walletHandle = new StateHandle<WalletState>(
    saveController,
    new Migration<WalletState>[] { new WalletMigrationV2() },
    new StateInitializer<WalletState>[] { new WalletInitializer() });

var walletState = new StateRW<WalletState>(walletHandle);
```

`Initialize()` loads the document and must run before the first state access.
Every domain gets its own `ServiceSave`; pass empty arrays when a state has no
migrations or initializers.

### 5. Read and write

```csharp
public sealed class Wallet
{
    private readonly StateRW<WalletState> _state;

    public Wallet(StateRW<WalletState> state)
    {
        _state = state;
    }

    public int Coins
    {
        get
        {
            return _state.Read.Coins;
        }
    }

    public void AddCoins(int amount)
    {
        _state.Write.Coins += amount;
    }
}
```

### 6. Frame loop

```csharp
saveController.Initialize();

// every frame, in LateUpdate
saveController.Tick();

// on suspend and on quit
saveController.Flush();
```

`Tick()` saves the changed states once the domain cooldown has elapsed. `Flush()`
ignores the cooldown and runs before focus loss or exit.

## Concepts

**State** — a struct with a `[State]` attribute: domain, key and version. A handle
owns the data, and there is one handle per state for the whole session; it loads
on first access and stays in memory.

**Views** — read-only and read-write wrappers over a handle. They never copy
data: reading returns a read-only reference, writing returns a reference marked
as changed. Saving is a field assignment, not a separate call.

**Domains** — a state belongs to one domain, and each domain is served by its own
service with its own storage, key and cooldown. The controller routes states to
the matching service.

| Domain | Purpose |
| --- | --- |
| `Session` | data for the current run; the storage is up to you |
| `Local` | data on the device |
| `Persistent` | long-lived data, usually the platform save slot |

**When data is written** — changes accumulate in a set. Once per cooldown the
service serializes only the changed states, builds the document and writes it to
storage in one call. A state that was never written to stays out of the document.

**Versions** — on load the saved version is compared with the current one. When
it is lower, migrations apply in ascending order; when there is no data at all,
the initializer runs. A version can be bumped without a migration step, in which
case only the recorded number changes.

**Storage and serialization** — `IStorage` describes four operations over a
string value, and the bundled implementation works through `PlayerPrefs`.
`ISerializerSave` owns the format; by default it is JSON with one document per
domain.

## DI integration

Available with `com.egorlin.disolated` installed: the separate
`com.egorlin.storage.DIsolated` assembly is enabled by the
`STORAGE_DISOLATATED` define, which the package sets automatically through
`versionDefines` once the DI container is present. Without the package the
define stays off, the assembly is skipped and nothing is referenced.

```csharp
container.BindStateWithInitializer<WalletState>()
         .BindInitializer<WalletInitializer>();
```

| Method | Binds |
| --- | --- |
| `BindStateWithoutMigration<T>()` | handle, `StateRW<T>`, `StateRO<T>` |
| `BindStateWithMigration<T>()` | the same, returns a builder |
| `BindStateROWithoutMigration<T>()` | handle, `StateRO<T>` |
| `BindStateROWithMigration<T>()` | the same, returns a builder |
| `BindStateWithInitializer<T>()` | alias of `BindStateWithMigration<T>()` |
| `BindStateROWithInitializer<T>()` | alias of `BindStateROWithMigration<T>()` |

The builder adds `.BindMigration<M>()` and `.BindInitializer<I>()`. A dummy
migration and a dummy initializer are always bound, so states without them
resolve correctly.

## Save document format

```json
{
  "SaveId": "0c9c2f1e-6a4b-4f1e-9a51-2f0f0e1d7b3c",
  "FormatVersion": 1,
  "BinaryTimestampUtc": 638123456789012345,
  "MapStates": {
    "Wallet": {
      "Coins": 120,
      "Level": 4
    },
    "Settings": {
      "Music": true
    }
  },
  "MapMigration": {
    "Wallet": { "Version": 2 },
    "Settings": { "Version": 1 }
  }
}
```

`FormatVersion` describes the document envelope and is unrelated to a state
version. `SaveId` is created together with the document, and
`BinaryTimestampUtc` is the time of the last successful save.

## Profiler markers

| Marker | Covers |
| --- | --- |
| `Storage.Save.Total` | the whole save pass |
| `Storage.Save.State` | serializing one state |
| `Storage.Save.Document` | serializing the document |
| `Storage.Save.Set` | writing to storage |

## Limitations

- States must be structs.
- Saving runs on the main thread only.
- The whole document is rewritten on every save.
- Initializer values reach the save only after the first write to that state.

## License

MIT. See [LICENSE.md](LICENSE.md).
