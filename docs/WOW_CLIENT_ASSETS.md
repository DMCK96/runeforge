# Local WoW Client Assets

Runeforge can read required stock Interface textures and a focused set of stock UI definitions and
fonts from a user-owned World of Warcraft 3.3.5a client. Runeforge distributes no Blizzard
content, never changes the client or its MPQs, and does not place extracted files in projects or
releases.

## Normal workflow

1. Expand **WoW Client**, choose **Browse**, and select the directory containing `Wow.exe` and
   `Data`.
2. Runeforge validates exactly WoW 3.3.5a build 12340 and detects one locale.
3. Open FrameXML. Project-owned artwork resolves relative to the project file, and logical
   `Interface/...` references resolve from the managed cache.
4. Unresolved stock references are now resolved automatically: a normal Preview/DESIGN render of a
   logical reference on a cache miss materializes just that file plus the focused definition/font
   dependency set through the configured client and repaints. **Resolve Missing Assets** remains as
   a manual batch/extraction-and-reindex command (and reports provenance), but is not required for
   everyday rendering.
5. Use **Revalidate**, **Clear**, or **Clear Stock Cache** to refresh the client state, forget the
   selection, or remove only Runeforge-owned cached stock files.

Client configuration is optional. With no valid client, custom artwork and existing cached stock
art, definitions, and fonts continue to render; uncached stock references use explicit stand-ins
and diagnostics. FrameXML import never depends on client configuration and works offline.

## Validation and locale discovery

A plausible client must have `Wow.exe`, `Data`, and one locale directory containing its matching
`locale-<locale>.MPQ`. Runeforge reads the executable's UTF-16 `FileVersion` resource directly,
without Windows APIs, so a Windows installation can be validated on Linux. Only version
`3.3.5.12340` is supported. Other readable versions are reported as unsupported rather than used.

Locale directory names use the WoW `llCC` form (for example `enUS`). The architecture does not
hardcode `enUS`. Zero matches is invalid; more than one plausible locale is ambiguous and requires
the installation to be disambiguated before extraction.

## Archive precedence

Archives are discovered case-insensitively and assigned this low-to-high precedence:

1. global base archives: `common`, `common-2`, `expansion`, `lichking`;
2. locale base archives: `locale-<locale>`, `expansion-locale-<locale>`,
   `lichking-locale-<locale>`;
3. global `patch`, `patch-2`, `patch-3`, ... in numeric order;
4. locale `patch-<locale>`, `patch-<locale>-2`, `patch-<locale>-3`, ... in numeric order.

Lookup searches this list from highest to lowest priority. Installer backup, speech, and unrelated
archives are not searched for Interface artwork. This deterministic order selects locale patches
over global patches and later numbered patches over earlier/base data.

## Provider and MPQ implementation

Client and archive work is isolated behind `IWoWClientAssetProvider`, `IWoWArchiveReader`, and
`IWoWClientBuildReader`; the existing resolver and decoders do not know about MPQs. The provider
uses two pure-managed, read-only paths:

- `Nmpq.Standard` reads the official WotLK version-1 archives used by the acceptance client.
- `War3Net.IO.Mpq` is a fallback when Nmpq rejects a classic version-0 archive, including local
  custom patch archives. It is not used as an editor and Runeforge exposes no MPQ write operation.

Real-client probes showed Nmpq reading the three required official entries byte-identically, while
War3Net alone found those encrypted/sectorized entries but could not decode them. Conversely,
War3Net successfully reads the client's classic-header custom patch archive that Nmpq rejects.
The composite adapter is therefore smaller and easier to distribute than native StormLib while
covering both archive forms actually present.

Native StormLib was also evaluated: it is mature and works in mod-content-manager, but would add
platform-specific binaries, native loading/error handling, and RID-specific license/package work.
Reusing mod-content-manager would copy that native integration rather than provide a reusable .NET
component. `smpq`, MPQEditor, and old native-wrapper packages were rejected as production
dependencies. Runeforge's managed approach packages the same way on Linux x64 and Windows x64.

See `THIRD_PARTY_NOTICES.md` for licenses and upstream attribution. Nmpq.Standard is Apache-2.0;
War3Net and SharpZipLib are MIT. No third-party source was copied into Runeforge.

## Local storage and precedence

The selected client path is stored in the platform application-settings directory:

- Linux: `$XDG_CONFIG_HOME/Runeforge/settings.json`, normally
  `~/.config/Runeforge/settings.json`;
- Windows: `%APPDATA%\Runeforge\settings.json`.

The managed cache uses the platform local-application-data directory:

- Linux: `$XDG_DATA_HOME/Runeforge/assets/wow-3.3.5a-12340`, normally
  `~/.local/share/Runeforge/assets/wow-3.3.5a-12340`;
- Windows: `%LOCALAPPDATA%\Runeforge\assets\wow-3.3.5a-12340`.

These are local state, not portable project data. Resolution order:

1. project-owned artwork (`designAsset` / BarTexture with a project-relative path),
   resolved relative to the directory containing the `.fforge.json`, never shadowed;
2. logical WoW references (`Interface/...`, `Fonts/...`) resolved from the
   Runeforge-managed stock cache;
3. on a managed-cache miss, normal rendering automatically materializes the reference
   through the configured build-12340 client (the same safe extractor as **Resolve
   Missing Assets**, invoked without a button press);
4. legacy manual asset roots as an advanced/diagnostic fallback.

The configured WoW client is therefore authoritative for Blizzard stock art. A project no
longer needs an asset root to render `Interface/...` references: select the client once and a
normal resolve takes care of the cache. Manual roots remain supported only as a troubleshooting
and override escape hatch for unusual installations; `Add Asset Root` is no longer part of the
normal DESIGN toolbar (the ViewModel keeps the underlying APIs for advanced/back-compat use).

## Materialization, provenance, and safety

Only safe archive-relative paths below `Interface` or `Fonts` are accepted. The `Fonts` root is
needed only for the explicitly requested local client font; unrelated roots remain rejected. Rooted paths, drive syntax,
traversal (`.`/`..`), empty segments, malformed/doubled separators, and cache escapes are rejected.
Archive lookup is case-insensitive and extensionless references try `.tga`, `.blp`, then `.png`.

For each request, Runeforge locates the effective archive entry, requires nonempty bytes, writes a
temporary file, flushes it, and atomically moves it into the owned cache while rejecting symlink
escapes. The MPQ is opened for reading only. A machine-local provenance manifest records the
requested reference, client/build, locale, source MPQ, size, SHA-256, time, and cache path. The
inspector shows available provenance. Cache hits avoid reopening/extracting the entry.

## Focused stock definitions and fonts

Phase 5B requests only eleven additional resources needed by Native Hunts: five XML files, two Lua
files inspected as static evidence but never executed, `Fonts/FRIZQT__.TTF`, and three character-tab
atlases. `StockTemplateResolver` builds a deterministic in-memory index from those cached files. It
resolves the demonstrated font inheritance chains and `CharacterFrameTabButtonTemplate`, applies
effective geometry to a transient project clone, and preserves the imported project's declared
values unchanged. Reloading or clearing the managed cache invalidates the index.

The locally cached TrueType font is registered with Avalonia at runtime and measured with Skia. If
registration is unavailable, Runeforge retains the authoritative nominal metrics and reports that
the host fallback is being used; it does not claim pixel-perfect fidelity. Inspector lines identify
the stock definition and inheritance chain behind effective values.

This is not a general FrameXML runtime. Lua click/state behavior, live Dungeon Finder children,
runtime text, dynamic icons, and selected/disabled tab state remain explicit boundaries. See
`NATIVE_HUNTS_TEMPLATE_INVENTORY.md` for exact files, archive origins, and supported properties.

**Clear Stock Cache** refuses a symlink cache root and removes only the build-specific directory
owned by Runeforge. It never deletes the selected client, an MPQ, manual root, or project file.

## Advanced manual fallback

Manual roots remain supported if automatic reading fails for an unusual installation. With `smpq`
installed separately, a developer can extract a specific file into a private directory and add
that directory as an asset root, for example:

```bash
mkdir -p /tmp/frameforge-assets
cd /tmp/frameforge-assets
smpq -x /path/to/WoW/Data/enUS/patch-enUS-2.MPQ \
  'Interface/LFGFrame/UI-LFG-FRAME.blp'
```

Command syntax varies by `smpq` version. This is troubleshooting only: Runeforge never invokes or
packages `smpq`, and ordinary users do not need it.

## Custom clients (Ascension)

A folder with `Ascension.exe` instead of `Wow.exe` is accepted as a custom 3.3.5a client. Its executable carries no 12340 build, so the build check is skipped; the locale archive (`Data/<locale>/locale-<locale>.MPQ`) is still required. Every `.mpq` under `Data` counts, so all of the client's custom patches (`patch-A` .. `patch-Z`, `patch-CA`, `area-52/patch-D`, ...) are searched. They load in the client's order: base archives, locale base archives, global patches, locale patches, then archives in other folders, and a later archive overrides an earlier one. The asset cache records which client each file came from and extracts it again when the configured client changes.
