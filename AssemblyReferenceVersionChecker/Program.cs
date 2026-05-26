using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Loader;
using System.Text;

namespace AssemblyReferenceVersionChecker
{
    internal static class Program
    {
        private static int Main(string[] args)
        {
            try
            {
                Console.WriteLine("=== AssemblyReferenceVersionChecker ===");
                Console.WriteLine($"Start Time (UTC): {DateTime.UtcNow.ToString("u", CultureInfo.InvariantCulture)}");
                Console.WriteLine();

                if (args == null || args.Length < 2 || args.Length > 3)
                {
                    PrintUsage();
                    return ExitCodes.InvalidArguments;
                }

                string rootDirectory = args[0];
                string targetDllName = NormalizeDllName(args[1]);
                string csvOutputPath = args.Length == 3 ? args[2] : null;

                if (!Directory.Exists(rootDirectory))
                {
                    Console.WriteLine($"ERROR: Directory does not exist: {rootDirectory}");
                    return ExitCodes.DirectoryNotFound;
                }

                Console.WriteLine($"Root directory      : {rootDirectory}");
                Console.WriteLine($"Target DLL          : {targetDllName}");
                Console.WriteLine($"CSV Output          : {(string.IsNullOrWhiteSpace(csvOutputPath) ? "Disabled" : csvOutputPath)}");
                Console.WriteLine($"Recursive search    : Enabled");
                Console.WriteLine($"Ignore resource DLL : Enabled");
                Console.WriteLine("Logging mode        : Verbose");
                Console.WriteLine();

                ILogger logger = new ConsoleLogger();
                IAssemblyReferenceScanner scanner = new AssemblyReferenceScanner(logger);

                ScanResult result = scanner.Scan(rootDirectory, targetDllName);

                Console.WriteLine();
                Console.WriteLine("=== Scan Summary ===");
                Console.WriteLine($"Total files scanned         : {result.TotalFilesScanned}");
                Console.WriteLine($"Managed assemblies scanned  : {result.ManagedAssembliesScanned}");
                Console.WriteLine($"Native/COM binaries ignored : {result.NativeOrComIgnored}");
                Console.WriteLine($"Resource DLLs ignored       : {result.ResourceDllsIgnored}");
                Console.WriteLine($"Unique assemblies with ref  : {result.Matches.Select(m => m.AssemblyPath).Distinct().Count()}");
                Console.WriteLine();

                if (result.Matches.Any())
                {
                    Console.WriteLine("=== Matching Assemblies ===");
                    foreach (var group in result.Matches.GroupBy(m => m.AssemblyPath).OrderBy(g => g.Key))
                    {
                        Console.WriteLine($"Assembly: {group.Key}");
                        foreach (var match in group)
                        {
                            Console.WriteLine(
                                $"  -> References {match.ReferencedAssemblyName} " +
                                $"Version {match.ReferencedVersion} ({match.ReferenceType})");
                        }
                        Console.WriteLine();
                    }
                }
                else
                {
                    Console.WriteLine("No assemblies were found referencing the specified DLL.");
                }

                if (!string.IsNullOrWhiteSpace(csvOutputPath))
                {
                    IResultWriter writer = new CsvResultWriter(csvOutputPath, logger);
                    writer.Write(result);
                }

                Console.WriteLine("=== End ===");
                return ExitCodes.Success;
            }
            catch (Exception ex)
            {
                Console.WriteLine("FATAL ERROR: An unhandled exception occurred.");
                Console.WriteLine(ex.ToString());
                return ExitCodes.UnhandledException;
            }
        }

        private static void PrintUsage()
        {
            Console.WriteLine("Usage:");
            Console.WriteLine(@"  AssemblyReferenceVersionChecker.exe ""C:\Temp\AllDlls"" MyCustomLib.dll [""C:\Temp\output.csv""]");
            Console.WriteLine();
        }

        private static string NormalizeDllName(string dllName)
        {
            dllName = dllName.Trim();
            return dllName.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)
                ? dllName
                : dllName + ".dll";
        }
    }

    #region Abstractions

    internal interface IAssemblyReferenceScanner
    {
        ScanResult Scan(string rootDirectory, string targetDllName);
    }

    internal interface ILogger
    {
        void Debug(string message);
        void Info(string message);
        void Warning(string message);
        void Error(string message);
    }

    internal interface IResultWriter
    {
        void Write(ScanResult result);
    }

    #endregion

    #region Implementations

    /// <summary>
    /// Scans managed assemblies using reflection-only loading and builds a dependency graph
    /// to find both direct and indirect references.
    /// </summary>
    internal sealed class AssemblyReferenceScanner : IAssemblyReferenceScanner
    {
        private readonly ILogger _logger;
        private static readonly AssemblyNameComparer AssemblyNameComparer = new AssemblyNameComparer();

        public AssemblyReferenceScanner(ILogger logger)
        {
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        public ScanResult Scan(string rootDirectory, string targetDllName)
        {
            var result = new ScanResult();
            string targetSimpleName = Path.GetFileNameWithoutExtension(targetDllName);

            // 1. Index all assemblies in the directory
            var allAssemblies = IndexAssemblies(rootDirectory, result);

            // 2. For each assembly, find all paths to the target
            var memo = new Dictionary<string, List<AssemblyName>>(); // Memoization cache

            foreach (var assemblyDetails in allAssemblies.Values)
            {
                var directReferences = assemblyDetails.ReferencedAssemblies
                    .Where(r => string.Equals(r.Name, targetSimpleName, StringComparison.OrdinalIgnoreCase))
                    .ToList();

                // Find and add direct references
                foreach (var directRef in directReferences)
                {
                    result.Matches.Add(new ReferenceMatch
                    {
                        AssemblyPath = assemblyDetails.FilePath,
                        ReferencedAssemblyName = directRef.Name,
                        ReferencedVersion = directRef.Version?.ToString() ?? "Unknown",
                        ReferenceType = "Direct"
                    });
                }

                // Find and add indirect references
                var indirectReferences = new List<AssemblyName>();
                foreach (var assemblyRef in assemblyDetails.ReferencedAssemblies.Where(r => !string.Equals(r.Name, targetSimpleName, StringComparison.OrdinalIgnoreCase)))
                {
                    if (allAssemblies.TryGetValue(assemblyRef.Name, out var dependencyDetails))
                    {
                        indirectReferences.AddRange(FindDependenciesIterative(dependencyDetails, targetSimpleName, allAssemblies, memo));
                    }
                }

                foreach (var indirectRef in indirectReferences.Distinct(AssemblyNameComparer))
                {
                    if (directReferences.All(dr => !AssemblyNameComparer.Equals(dr, indirectRef)))
                    {
                        result.Matches.Add(new ReferenceMatch
                        {
                            AssemblyPath = assemblyDetails.FilePath,
                            ReferencedAssemblyName = indirectRef.Name,
                            ReferencedVersion = indirectRef.Version?.ToString() ?? "Unknown",
                            ReferenceType = "Indirect"
                        });
                    }
                }
            }

            return result;
        }

        private List<AssemblyName> FindDependenciesIterative(
            AssemblyDetails startAssembly,
            string targetSimpleName,
            IReadOnlyDictionary<string, AssemblyDetails> allAssemblies,
            IDictionary<string, List<AssemblyName>> memo)
        {
            var finalVersions = new HashSet<AssemblyName>(AssemblyNameComparer);
            var traversalStack = new Stack<AssemblyDetails>();
            var visitedInTraversal = new HashSet<string>();

            traversalStack.Push(startAssembly);
            visitedInTraversal.Add(startAssembly.Name);

            while (traversalStack.Count > 0)
            {
                var currentAssembly = traversalStack.Pop();

                // If result for this node is already computed, use it and stop traversing this path
                if (memo.TryGetValue(currentAssembly.Name, out var cachedVersions))
                {
                    foreach (var version in cachedVersions)
                    {
                        finalVersions.Add(version);
                    }
                    continue;
                }

                // Check for direct references to the target from the current node
                foreach (var directRef in currentAssembly.ReferencedAssemblies.Where(r => string.Equals(r.Name, targetSimpleName, StringComparison.OrdinalIgnoreCase)))
                {
                    finalVersions.Add(directRef);
                }

                // Push unvisited dependencies onto the stack
                foreach (var childRef in currentAssembly.ReferencedAssemblies.Where(r => !string.Equals(r.Name, targetSimpleName, StringComparison.OrdinalIgnoreCase)))
                {
                    if (allAssemblies.TryGetValue(childRef.Name, out var dependencyDetails) && !visitedInTraversal.Contains(dependencyDetails.Name))
                    {
                        visitedInTraversal.Add(dependencyDetails.Name);
                        traversalStack.Push(dependencyDetails);
                    }
                }
            }

            // The original recursive implementation implicitly cached results for sub-problems.
            // This iterative version calculates the full dependency set for the given 'startAssembly'
            // in one go. We can still cache the result for the top-level 'startAssembly'.
            var resultList = finalVersions.ToList();
            if (!memo.ContainsKey(startAssembly.Name))
            {
                memo.Add(startAssembly.Name, resultList);
            }
            
            return resultList;
        }


        private Dictionary<string, AssemblyDetails> IndexAssemblies(string rootDirectory, ScanResult result)
        {
            var assemblyMap = new Dictionary<string, AssemblyDetails>(StringComparer.OrdinalIgnoreCase);
            
            // Get all DLLs from the directory being scanned, recursively.
            var assemblyPaths = Directory.GetFiles(rootDirectory, "*.dll", SearchOption.AllDirectories)
                .Concat(Directory.GetFiles(rootDirectory, "*.exe", SearchOption.AllDirectories))
                .ToList();

            // Get all DLLs from the runtime directory where this tool is running, to resolve base libraries.
            var runtimeDir = Path.GetDirectoryName(typeof(object).Assembly.Location);
            if (Directory.Exists(runtimeDir))
            {
                assemblyPaths.AddRange(Directory.GetFiles(runtimeDir, "*.dll"));
            }

            var resolver = new PathAssemblyResolver(assemblyPaths.Distinct());
            using (var mlc = new MetadataLoadContext(resolver))
            {
                IEnumerable<string> filesToScan = Directory.EnumerateFiles(
                    rootDirectory, "*.*", SearchOption.AllDirectories)
                    .Where(f => f.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".exe", StringComparison.OrdinalIgnoreCase));

                foreach (string filePath in filesToScan)
                {
                    result.TotalFilesScanned++;

                    if (filePath.EndsWith(".resources.dll", StringComparison.OrdinalIgnoreCase))
                    {
                        result.ResourceDllsIgnored++;
                        _logger.Debug($"{result.TotalFilesScanned}: Ignored resource DLL: {filePath}");
                        continue;
                    }

                    _logger.Debug($"{result.TotalFilesScanned}: Indexing file: {filePath}");

                    try
                    {
                        var assembly = mlc.LoadFromAssemblyPath(filePath);
                        var assemblyName = assembly.GetName();

                        if (assemblyMap.ContainsKey(assemblyName.Name))
                        {
                            _logger.Warning($"{result.TotalFilesScanned}: Duplicate assembly simple name '{assemblyName.Name}' found. Keeping first one found at '{assemblyMap[assemblyName.Name].FilePath}'. Ignoring this one at '{filePath}'.");
                            continue;
                        }
                        
                        result.ManagedAssembliesScanned++;

                        var details = new AssemblyDetails
                        {
                            Name = assemblyName.Name,
                            FilePath = filePath,
                            Assembly = assembly,
                            ReferencedAssemblies = assembly.GetReferencedAssemblies()
                        };
                        assemblyMap[assemblyName.Name] = details;
                    }
                    catch (BadImageFormatException)
                    {
                        result.NativeOrComIgnored++;
                        _logger.Warning($"{result.TotalFilesScanned}: Ignored native/COM binary: {filePath}");
                    }
                    catch (Exception ex)
                    {
                        _logger.Error($"{result.TotalFilesScanned}: Unexpected error while indexing '{filePath}': {ex.Message}");
                    }
                }
            }

            return assemblyMap;
        }
    }
	
	/// <summary>
    /// Custom comparer for AssemblyName to ensure uniqueness based on the full name string.
    /// </summary>
    internal sealed class AssemblyNameComparer : IEqualityComparer<AssemblyName>
    {
        public bool Equals(AssemblyName x, AssemblyName y)
        {
            if (ReferenceEquals(x, y)) return true;
            if (ReferenceEquals(x, null) || ReferenceEquals(y, null)) return false;
            return string.Equals(x.FullName, y.FullName, StringComparison.OrdinalIgnoreCase);
        }

        public int GetHashCode(AssemblyName obj)
        {
            return obj?.FullName?.ToUpperInvariant().GetHashCode() ?? 0;
        }
    }


    /// <summary>
    /// Writes scan results to a CSV file.
    /// </summary>
    internal sealed class CsvResultWriter : IResultWriter
    {
        private readonly string _outputPath;
        private readonly ILogger _logger;

        public CsvResultWriter(string outputPath, ILogger logger)
        {
            _outputPath = outputPath ?? throw new ArgumentNullException(nameof(outputPath));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        public void Write(ScanResult result)
        {
            try
            {
                _logger.Info($"Writing CSV output to '{_outputPath}'");

                Directory.CreateDirectory(Path.GetDirectoryName(_outputPath));

                var sb = new StringBuilder();
                sb.AppendLine("AssemblyPath,ReferencedAssembly,ReferencedVersion,ReferenceType");

                foreach (var match in result.Matches.OrderBy(m => m.AssemblyPath).ThenBy(m => m.ReferencedVersion))
                {
                    sb.AppendLine(
                        $"{Escape(match.AssemblyPath)}," +
                        $"{Escape(match.ReferencedAssemblyName)}," +
                        $"{Escape(match.ReferencedVersion)}," +
                        $"{Escape(match.ReferenceType)}");
                }

                File.WriteAllText(_outputPath, sb.ToString(), Encoding.UTF8);

                _logger.Info("CSV output successfully written.");
            }
            catch (Exception ex)
            {
                _logger.Error($"Failed to write CSV file: {ex}");
            }
        }

        private static string Escape(string value)
        {
            if (string.IsNullOrEmpty(value))
                return string.Empty;

            if (value.Contains(",") || value.Contains("\""))
            {
                value = value.Replace("\"", "\"\"");
                return $"\"{value}\"";
            }

            return value;
        }
    }

    /// <summary>
    /// Verbose console logger with severity and color.
    /// </summary>
    internal sealed class ConsoleLogger : ILogger
    {
        public void Debug(string message) => Write("[DBUG] ", message, ConsoleColor.Gray);
        public void Info(string message) => Write("[INFO] ", message, ConsoleColor.DarkGray);
        public void Warning(string message) => Write("[WARN] ", message, ConsoleColor.Yellow);
        public void Error(string message) => Write("[EROR] ", message, ConsoleColor.Red);

        private static void Write(string prefix, string message, ConsoleColor color)
        {
            var original = Console.ForegroundColor;
            try
            {
                Console.ForegroundColor = color;
                Console.WriteLine($"{prefix}{message}");
            }
            finally
            {
                Console.ForegroundColor = original;
            }
        }
    }

    #endregion

    #region Models

    internal sealed class ScanResult
    {
        public int TotalFilesScanned { get; set; }
        public int ManagedAssembliesScanned { get; set; }
        public int NativeOrComIgnored { get; set; }
        public int ResourceDllsIgnored { get; set; }

        public IList<ReferenceMatch> Matches { get; } = new List<ReferenceMatch>();
    }

    internal sealed class ReferenceMatch
    {
        public string AssemblyPath { get; set; }
        public string ReferencedAssemblyName { get; set; }
        public string ReferencedVersion { get; set; }
        public string ReferenceType { get; set; } // "Direct" or "Indirect"
    }

    internal sealed class AssemblyDetails
    {
        public string Name { get; set; }
        public string FilePath { get; set; }
        public Assembly Assembly { get; set; }
        public AssemblyName[] ReferencedAssemblies { get; set; }
    }

    #endregion

    #region Exit Codes

    internal static class ExitCodes
    {
        public const int Success = 0;
        public const int InvalidArguments = 1;
        public const int DirectoryNotFound = 2;
        public const int UnhandledException = 99;
    }

    #endregion
}