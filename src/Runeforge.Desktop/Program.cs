using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Runeforge.Desktop.Assets;
using Runeforge.Sim;
using Runeforge.Desktop.Services;
using Runeforge.Core.Export;
using Runeforge.Core.Serialization;
using Runeforge.Core.Viewing;
using System.Text.Json;

namespace Runeforge.Desktop;

/// <summary>
/// Process entry point.
/// </summary>
/// <remarks>
/// <c>--smoke</c> (or <c>RUNEFORGE_SMOKE=1</c>) runs the built-in self-check instead of
/// leaving the editor open. See <see cref="SmokeTest"/>.
/// </remarks>
internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        var compareIndex = Array.IndexOf(args, "--compare-wow-landmarks");
        if (compareIndex >= 0)
        {
            if (compareIndex + 1 >= args.Length)
            {
                Console.Error.WriteLine("Usage: Runeforge --compare-wow-landmarks <landmarks.json> [report.json]");
                return 2;
            }
            try
            {
                var options = new JsonSerializerOptions
                {
                    PropertyNameCaseInsensitive = true,
                    PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
                    WriteIndented = true,
                };
                var samples = JsonSerializer.Deserialize<VisualLandmarkSample[]>(
                    File.ReadAllText(Path.GetFullPath(args[compareIndex + 1])), options)
                    ?? throw new InvalidDataException("The landmark file did not contain an array.");
                var report = VisualLandmarkComparison.Compare(samples);
                var json = JsonSerializer.Serialize(report, options);
                if (compareIndex + 2 < args.Length && !args[compareIndex + 2].StartsWith("--", StringComparison.Ordinal))
                    File.WriteAllText(Path.GetFullPath(args[compareIndex + 2]), json);
                Console.WriteLine(json);
                return 0;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException
                                       or InvalidDataException or JsonException or ArgumentException)
            {
                Console.Error.WriteLine(ex.Message);
                return 2;
            }
        }

        var exportIndex = Array.IndexOf(args, "--export-wow335");
        if (exportIndex >= 0)
        {
            if (exportIndex + 2 >= args.Length)
            {
                Console.Error.WriteLine("Usage: Runeforge --export-wow335 <project.runeforge.json> <destination-directory> [--texture-format blp2|tga] [--preserve-source-resolution]");
                return 2;
            }
            try
            {
                var projectPath = Path.GetFullPath(args[exportIndex + 1]);
                var parsed = ProjectCodec.Parse(File.ReadAllText(projectPath));
                if (!parsed.Ok)
                {
                    Console.Error.WriteLine(parsed.ErrorText);
                    return 2;
                }
                var formatIndex = Array.IndexOf(args, "--texture-format");
                var format = formatIndex < 0 || formatIndex + 1 < args.Length && args[formatIndex + 1] == "blp2"
                    ? WowTextureFormat.Blp2Dxt5
                    : formatIndex + 1 < args.Length && args[formatIndex + 1] == "tga"
                        ? WowTextureFormat.Tga
                        : throw new InvalidDataException("--texture-format must be 'blp2' or 'tga'.");
                var options = new Wow335ExportOptions
                {
                    TextureFormat = format,
                    ResolutionPolicy = args.Contains("--preserve-source-resolution", StringComparer.Ordinal)
                        ? WowTextureResolutionPolicy.PreserveSource
                        : WowTextureResolutionPolicy.Conservative,
                };
                var result = Wow335Exporter.Export(parsed.Project!, projectPath,
                    Path.GetFullPath(args[exportIndex + 2]), options);
                foreach (var diagnostic in result.Diagnostics)
                    Console.WriteLine($"{diagnostic.Severity.ToString().ToUpperInvariant()} {diagnostic.Code}: {diagnostic.Message}");
                Console.WriteLine(result.Summary);
                return result.Success ? 0 : 2;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
            {
                Console.Error.WriteLine(ex.Message);
                return 2;
            }
        }

        var listIndex = Array.IndexOf(args, "--list-game-ui");
        if (listIndex >= 0)
        {
            if (listIndex + 1 >= args.Length)
            {
                Console.Error.WriteLine("Usage: Runeforge --list-game-ui <client directory> [filter]");
                return 2;
            }

            var filter = listIndex + 2 < args.Length ? args[listIndex + 2] : null;
            foreach (var entry in GameUiCatalog.Scan(Path.GetFullPath(args[listIndex + 1]))
                         .Where(e => filter is null || e.Path.Contains(filter, StringComparison.OrdinalIgnoreCase)))
                Console.WriteLine($"{entry.Source}	{entry.Path}	{Path.GetFileName(entry.PhysicalPath)}");
            return 0;
        }

        var statsIndex = Array.IndexOf(args, "--game-ui-stats");
        if (statsIndex >= 0 && statsIndex + 1 < args.Length)
        {
            var entries = GameUiCatalog.Scan(Path.GetFullPath(args[statsIndex + 1]));
            foreach (var entry in entries)
            {
                var bytes = GameUiCatalog.Read(entry);
                if (bytes is null)
                    continue;
                var text = System.Text.Encoding.UTF8.GetString(bytes);
                int Count(string needle) => (text.Length - text.Replace(needle, string.Empty, StringComparison.OrdinalIgnoreCase).Length) / needle.Length;
                Console.WriteLine($"{Count(" file=\"")}	{Count("<Texture")}	{Count("virtual=\"true\"")}	{entry.Path}");
            }

            return 0;
        }

        var inheritsIndex = Array.IndexOf(args, "--inherits-game-ui");
        if (inheritsIndex >= 0 && inheritsIndex + 2 < args.Length)
        {
            var found = GameUiCatalog.Scan(Path.GetFullPath(args[inheritsIndex + 1]), null, [".xml", ".lua"]);
            var source = new ClientFileSource(found);
            var prefix = args[inheritsIndex + 2].Replace('/', (char)92);
            var pattern = new System.Text.RegularExpressions.Regex(@"inherits=""([^""]+)""|CreateFrame\(\s*""\w+""\s*,[^,]*,[^,]*,\s*""([^""]+)""");
            var counts = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var entry in found.Where(e => e.Path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)))
            {
                foreach (System.Text.RegularExpressions.Match match in pattern.Matches(source.ReadText(entry.Path) ?? string.Empty))
                {
                    foreach (var name in (match.Groups[1].Success ? match.Groups[1].Value : match.Groups[2].Value).Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
                        counts[name] = counts.GetValueOrDefault(name) + 1;
                }
            }

            foreach (var (name, count) in counts.OrderByDescending(p => p.Value).Take(60))
                Console.WriteLine($"{count}	{name}");
            return 0;
        }

        var grepIndex = Array.IndexOf(args, "--grep-game-ui");
        if (grepIndex >= 0 && grepIndex + 2 < args.Length)
        {
            var found = GameUiCatalog.Scan(Path.GetFullPath(args[grepIndex + 1]), null, [".xml", ".lua", ".toc"]);
            var source = new ClientFileSource(found);
            foreach (var entry in found)
            {
                if (source.ReadText(entry.Path) is { } text && text.Contains(args[grepIndex + 2], StringComparison.Ordinal))
                    Console.WriteLine($"{entry.Path}	{Path.GetFileName(entry.PhysicalPath)}");
            }

            return 0;
        }

        var simIndex = Array.IndexOf(args, "--simulate-game-ui");
        if (simIndex >= 0 && simIndex + 3 < args.Length)
        {
            var client = Path.GetFullPath(args[simIndex + 1]);
            var entries = GameUiCatalog.Scan(client, null, [".xml", ".lua", ".toc"]);
            var wanted = DictionaryFileSource.Normalize(args[simIndex + 2]);
            var target = entries.FirstOrDefault(e => e.Path.Equals(wanted, StringComparison.OrdinalIgnoreCase));
            if (target is null)
            {
                Console.Error.WriteLine("The client has no such UI file.");
                return 2;
            }

            var session = new SimulationSession(entries, target) { ClientRoot = client };
            var loaded = session.Run();
            File.WriteAllText(Path.GetFullPath(args[simIndex + 3]), ProjectCodec.Serialize(session.Panel!));
            Console.WriteLine($"loaded={loaded} frames={session.Panel!.Frames.Count} errors={session.Errors.Count} missingTemplates={session.World!.MissingTemplates.Count} missingApis={session.Missing.Count}");
            if (Environment.GetEnvironmentVariable("RUNEFORGE_SIM_PROBE") is { Length: > 0 } probe)
            {
                var before = session.World.Output.Count;
                if (!session.World.Run(File.Exists(probe) ? File.ReadAllText(probe) : probe, "probe"))
                    Console.WriteLine("PROBE ERROR " + session.World.Errors[^1]);
                foreach (var line in session.World.Output.Skip(before))
                    Console.WriteLine("PROBE " + line);
            }

            if (Environment.GetEnvironmentVariable("RUNEFORGE_SIM_ENV") == "1")
            {
                foreach (var error in session.EnvironmentProblems)
                    Console.WriteLine("ENV " + error);
            }

            Console.WriteLine("TIMINGS " + string.Join(", ", session.Timings));
            if (session.PlaceholderStrings.Count > 0)
                Console.WriteLine("PLACEHOLDERS " + string.Join(", ", session.PlaceholderStrings));

            foreach (var error in session.Errors.Take(30))
                Console.WriteLine("ERROR " + error);
            foreach (var template in session.World.MissingTemplates.Take(20))
                Console.WriteLine("TEMPLATE " + template);
            foreach (var (api, count) in session.Missing.OrderByDescending(p => p.Value).Take(40))
                Console.WriteLine($"API {api} x{count}");
            return 0;
        }

        var runIndex = Array.IndexOf(args, "--run-game-ui");
        if (runIndex >= 0 && runIndex + 2 < args.Length)
        {
            var client = Path.GetFullPath(args[runIndex + 1]);
            var entries = GameUiCatalog.Scan(client, null, [".xml", ".lua", ".toc"]);
            var files = new ClientFileSource(entries);
            var world = new Runeforge.Sim.SimWorld { Files = files };
            var target = args[runIndex + 2].Replace('/', '\\');
            var addon = entries.FirstOrDefault(e => e.Path.Equals(target, StringComparison.OrdinalIgnoreCase))?.Addon;
            foreach (var entry in entries.Where(e => e.Path.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)
                         && (e.Path.Contains("\\FrameXML\\", StringComparison.OrdinalIgnoreCase)
                             || e.Path.Contains("\\GlueXML\\", StringComparison.OrdinalIgnoreCase)
                             || e.Path.Contains("\\SharedXML\\", StringComparison.OrdinalIgnoreCase)
                             || e.Addon.Equals(addon, StringComparison.OrdinalIgnoreCase))))
            {
                if (files.ReadText(entry.Path) is { } text)
                    world.RegisterTemplates(text);
            }

            var loaded = world.LoadFile(target);
            Console.WriteLine($"loaded={loaded} objects={world.Objects.Count} errors={world.Errors.Count} missingTemplates={world.MissingTemplates.Count} missingApis={world.Missing.Count}");
            foreach (var error in world.Errors.Take(40))
                Console.WriteLine("ERROR " + error);
            foreach (var template in world.MissingTemplates.Take(20))
                Console.WriteLine("TEMPLATE " + template);
            foreach (var (api, count) in world.Missing.OrderByDescending(p => p.Value).Take(30))
                Console.WriteLine($"API {api} x{count}");
            return 0;
        }

        var readGameIndex = Array.IndexOf(args, "--read-game-ui");
        if (readGameIndex >= 0)
        {
            if (readGameIndex + 3 >= args.Length)
            {
                Console.Error.WriteLine("Usage: Runeforge --read-game-ui <client directory> <Interface/Path/File.xml> <output file>");
                return 2;
            }

            var wanted = args[readGameIndex + 2].Replace('/', '\\');
            var readRoot = Path.GetFullPath(args[readGameIndex + 1]);
            var found = GameUiCatalog.Scan(readRoot, null, [".xml", ".lua", ".toc"])
                .FirstOrDefault(e => e.Path.Equals(wanted, StringComparison.OrdinalIgnoreCase));
            var text = found is null ? new ClientFileSource([], null, GameUiCatalog.DiscoverArchives(readRoot)).ReadText(wanted) : null;
            var bytes = found is not null ? GameUiCatalog.Read(found) : text is null ? null : System.Text.Encoding.UTF8.GetBytes(text);
            if (bytes is null)
            {
                Console.Error.WriteLine("The client has no such UI file.");
                return 2;
            }

            File.WriteAllBytes(Path.GetFullPath(args[readGameIndex + 3]), bytes);
            Console.WriteLine($"Wrote {bytes.Length} bytes from {found?.Path ?? wanted + " (not in any listfile)"}.");
            return 0;
        }

        var importGameIndex = Array.IndexOf(args, "--import-game-ui");
        if (importGameIndex >= 0)
        {
            if (importGameIndex + 3 >= args.Length)
            {
                Console.Error.WriteLine("Usage: Runeforge --import-game-ui <client directory> <Interface/Path/File.xml> <output.runeforge.json>");
                return 2;
            }

            var result = GameUiImporter.Import(Path.GetFullPath(args[importGameIndex + 1]), args[importGameIndex + 2]);
            if (result?.Project is null)
            {
                Console.Error.WriteLine(result is null
                    ? "The client has no such UI file."
                    : string.Join(Environment.NewLine, result.Errors.Select(e => e.Message)));
                return 2;
            }

            File.WriteAllText(Path.GetFullPath(args[importGameIndex + 3]), ProjectCodec.Serialize(result.Project));
            Console.WriteLine($"Imported {result.ElementsDiscovered} elements ({result.FullySupported} full, {result.PartiallySupported} partial, {result.Unsupported} unsupported) with {result.Warnings.Count} warning(s).");
            return 0;
        }

        var mockIndex = Array.IndexOf(args, "--mock-data");
        if (mockIndex >= 0)
        {
            if (mockIndex + 2 >= args.Length || args[mockIndex + 1] is not ("default" or "enchanting"))
            {
                Console.Error.WriteLine("Usage: Runeforge --mock-data <default|enchanting> <out.json>");
                return 2;
            }

            var generated = args[mockIndex + 1] == "enchanting" ? MockGenerators.Enchanting() : MockGenerators.Default();
            File.WriteAllText(Path.GetFullPath(args[mockIndex + 2]), generated.ToJson());
            Console.WriteLine($"Wrote the {args[mockIndex + 1]} mock data.");
            return 0;
        }

        var addonIndex = Array.IndexOf(args, "--simulate-addon");
        if (addonIndex >= 0)
        {
            if (addonIndex + 5 >= args.Length)
            {
                Console.Error.WriteLine("Usage: Runeforge --simulate-addon <client directory|-> <addon folder> <toc file> <data.json|-> <out.runeforge.json>");
                return 2;
            }

            var clientArg = args[addonIndex + 1];
            var dataArg = args[addonIndex + 4];
            var data = dataArg == "-" ? MockGenerators.Enchanting() : MockData.FromJson(File.ReadAllText(Path.GetFullPath(dataArg)));
            var environment = clientArg == "-"
                ? null
                : new ClientEnvironment(GameUiCatalog.Scan(Path.GetFullPath(clientArg), null, [".xml", ".lua", ".toc"]), Path.GetFullPath(clientArg));
            var tabs = AddonTabs.FromData(data);
            var project = AddonSimulation.Run(Path.GetFullPath(args[addonIndex + 2]), args[addonIndex + 3], data, tabs, environment, out var addonErrors);
            File.WriteAllText(Path.GetFullPath(args[addonIndex + 5]), ProjectCodec.Serialize(project));
            Console.WriteLine($"frames={project.Frames.Count} states={project.Editor.DesignStates.Count} errors={addonErrors.Count}");
            foreach (var error in addonErrors.Take(60))
                Console.WriteLine("ERROR " + error);
            return 0;
        }

        var frameXmlIndex = Array.IndexOf(args, "--export-framexml");
        if (frameXmlIndex >= 0)
        {
            if (frameXmlIndex + 4 >= args.Length)
            {
                Console.Error.WriteLine("Usage: Runeforge --export-framexml <project.runeforge.json> <output folder> <addon name> <file.xml> [--client <client folder>]");
                return 2;
            }

            var projectPath = Path.GetFullPath(args[frameXmlIndex + 1]);
            var parsedProject = ProjectCodec.Parse(File.ReadAllText(projectPath));
            if (!parsedProject.Ok)
            {
                Console.Error.WriteLine(parsedProject.ErrorText);
                return 2;
            }

            var clientIndex = Array.IndexOf(args, "--client");
            var globals = clientIndex >= 0 && clientIndex + 1 < args.Length ? ClientGlobals.Scan(Path.GetFullPath(args[clientIndex + 1])) : null;
            var diagnostics = FrameXmlPackage.Write(parsedProject.Project!, Path.GetDirectoryName(projectPath)!, Path.GetFullPath(args[frameXmlIndex + 2]),
                args[frameXmlIndex + 3], args[frameXmlIndex + 4], globals is null ? null : globals.Contains);
            foreach (var diagnostic in diagnostics)
                Console.WriteLine($"{diagnostic.Severity.ToString().ToUpperInvariant()} {diagnostic.Code}: {diagnostic.Message}");
            return diagnostics.Any(d => d.Severity == Runeforge.Core.Export.ExportSeverity.Error) ? 1 : 0;
        }

        var luaIndex = Array.IndexOf(args, "--export-lua");
        if (luaIndex >= 0)
        {
            if (luaIndex + 2 >= args.Length)
            {
                Console.Error.WriteLine("Usage: Runeforge --export-lua <project.runeforge.json> <directory>");
                return 2;
            }

            try
            {
                var parsed = ProjectCodec.Parse(File.ReadAllText(Path.GetFullPath(args[luaIndex + 1])));
                if (!parsed.Ok)
                {
                    Console.Error.WriteLine(parsed.ErrorText);
                    return 2;
                }

                var package = LuaAddonExporter.Export(parsed.Project!, Path.GetFullPath(args[luaIndex + 2]));
                foreach (var diagnostic in package.Diagnostics)
                    Console.WriteLine($"{diagnostic.Severity.ToString().ToUpperInvariant()} {diagnostic.Code}: {diagnostic.Message}");
                Console.WriteLine($"Exported addon {package.Namespace} with {package.Files.Count} files.");
                return 0;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Console.Error.WriteLine(ex.Message);
                return 2;
            }
        }

        var screenshotIndex = Array.IndexOf(args, "--screenshot");
        if (screenshotIndex >= 0 && screenshotIndex + 1 < args.Length)
        {
            ScreenshotMode.OutputDirectory = Path.GetFullPath(args[screenshotIndex + 1]);
            var clientIndex = Array.IndexOf(args, "--client");
            if (clientIndex >= 0 && clientIndex + 1 < args.Length)
                ScreenshotMode.ClientPath = Path.GetFullPath(args[clientIndex + 1]);
            ScreenshotMode.Simulate = args.Contains("--simulate", StringComparer.Ordinal);
            var projectIndex = Array.IndexOf(args, "--project");
            if (projectIndex >= 0 && projectIndex + 1 < args.Length)
                ScreenshotMode.ProjectPath = Path.GetFullPath(args[projectIndex + 1]);
            var panelIndex = Array.IndexOf(args, "--panel");
            if (panelIndex >= 0 && panelIndex + 1 < args.Length)
                ScreenshotMode.PanelPath = args[panelIndex + 1];
            var gameIndex = Array.IndexOf(args, "--game-client");
            if (gameIndex >= 0 && gameIndex + 1 < args.Length)
                ScreenshotMode.GameClientPath = Path.GetFullPath(args[gameIndex + 1]);
        }

        var smoke = args.Contains("--smoke", StringComparer.Ordinal) ||
                    Environment.GetEnvironmentVariable("RUNEFORGE_SMOKE") is "1";

        var builder = AppBuilder.Configure<App>()
            .UsePlatformDetect()
#if DEBUG
            .WithDeveloperTools()
#endif
            .WithInterFont()
            .LogToTrace();

        // In smoke mode App queues the self-check once the real window exists; see
        // SmokeTest.IsRequested.
        SmokeTest.IsRequested = smoke;

        return builder.StartWithClassicDesktopLifetime(args);
    }
}
