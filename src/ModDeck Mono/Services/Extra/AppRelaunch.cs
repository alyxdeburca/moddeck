using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;

namespace ArisenStudio.Services.Extra
{
    /// <summary>The program and arguments that relaunch the app. Built by <see cref="AppRelaunch.BuildPlan" />.</summary>
    internal sealed class RelaunchPlan
    {
        public RelaunchPlan(string fileName, string arguments)
        {
            FileName = fileName;
            Arguments = arguments;
        }

        /// <summary>The program to start: "mono" under Mono, otherwise the executable itself.</summary>
        public string FileName { get; private set; }

        /// <summary>The full argument string, already quoted.</summary>
        public string Arguments { get; private set; }
    }

    /// <summary>
    /// Relaunch for Clear and Restart (ledger MW2-063). Old MainWindow.cs:5452-5455 called Application.Restart(). Under Mono
    /// the running program is "mono" plus the assembly path; a mkbundle ELF runs directly. Nothing starts unless the caller
    /// passes allowed = true, and the shell passes it only outside smoke mode.
    /// UNVERIFIED on Mono: the restart has not been run. Application.Restart() on Mono is not relied on.
    /// </summary>
    internal static class AppRelaunch
    {
        /// <summary>Starts a process. Replaceable, so self-checks record the call instead of starting one.</summary>
        public delegate void StartProcess(ProcessStartInfo info);

        /// <summary>True when the code runs on the Mono runtime (the Mono.Runtime type is present).</summary>
        public static bool IsMonoRuntime()
        {
            return Type.GetType("Mono.Runtime") != null;
        }

        /// <summary>
        /// Builds the relaunch command. Pure. Returns null when there is no target to start.
        /// </summary>
        /// <param name="monoRuntime">True under Mono: the program is monoExecutable and the entry assembly comes first.</param>
        /// <param name="entryLocation">Assembly.GetEntryAssembly().Location. Empty falls back to the first command-line word (mkbundle).</param>
        /// <param name="commandLineArgs">Environment.GetCommandLineArgs(). Index 0 is the program and is not passed on.</param>
        /// <param name="monoExecutable">The mono program name, normally "mono". Blank uses "mono".</param>
        public static RelaunchPlan BuildPlan(bool monoRuntime, string entryLocation, string[] commandLineArgs, string monoExecutable)
        {
            string target = string.IsNullOrWhiteSpace(entryLocation) ? FirstWord(commandLineArgs) : entryLocation;
            if (string.IsNullOrWhiteSpace(target))
            {
                return null;
            }
            string arguments = JoinArguments(commandLineArgs);
            if (!monoRuntime)
            {
                return new RelaunchPlan(target, arguments);
            }
            string runner = string.IsNullOrWhiteSpace(monoExecutable) ? "mono" : monoExecutable;
            string withTarget = Quote(target) + (arguments.Length > 0 ? " " + arguments : string.Empty);
            return new RelaunchPlan(runner, withTarget);
        }

        /// <summary>
        /// True when the image is a Mono runtime binary ("mono" or "mono-sgen"), judged by the file name only.
        /// </summary>
        public static bool IsMonoImage(string imagePath)
        {
            if (string.IsNullOrWhiteSpace(imagePath))
            {
                return false;
            }
            string name = Path.GetFileName(imagePath.Trim());
            return name == "mono" || name == "mono-sgen";
        }

        /// <summary>
        /// Decides the relaunch from facts the caller has read. Pure. Order: (1) not Mono: as BuildPlan(false, entry).
        /// (2) Mono and the entry assembly is an existing file: as BuildPlan(true, entry), that is mono plus the assembly.
        /// (3) Mono and the entry is not on disk (mkbundle ELF, bare entry name): the process image, when it is resolved and is
        /// not a mono binary. (4) Otherwise null, so nothing starts and the caller keeps its window open.
        /// </summary>
        public static RelaunchPlan BuildCurrentPlan(bool monoRuntime, string entryLocation, bool entryOnDisk, string imagePath,
            string[] commandLineArgs, string monoExecutable)
        {
            if (!monoRuntime)
            {
                return BuildPlan(false, entryLocation, commandLineArgs, monoExecutable);
            }
            if (entryOnDisk)
            {
                return BuildPlan(true, entryLocation, commandLineArgs, monoExecutable);
            }
            if (string.IsNullOrWhiteSpace(imagePath) || IsMonoImage(imagePath))
            {
                return null;
            }
            return BuildPlan(false, imagePath, commandLineArgs, monoExecutable);
        }

        /// <summary>
        /// Joins the command-line words after index 0, each quoted where needed. Null or one-word input gives an empty string.
        /// </summary>
        public static string JoinArguments(string[] commandLineArgs)
        {
            if (commandLineArgs == null || commandLineArgs.Length < 2)
            {
                return string.Empty;
            }
            StringBuilder sb = new StringBuilder();
            for (int i = 1; i < commandLineArgs.Length; i++)
            {
                if (i > 1)
                {
                    sb.Append(' ');
                }
                sb.Append(Quote(commandLineArgs[i] ?? string.Empty));
            }
            return sb.ToString();
        }

        /// <summary>
        /// Quotes one argument using the Windows command-line rules that Mono also follows. An argument with no space,
        /// tab or quote is returned as it is. Backslashes before a quote, and trailing backslashes, are doubled.
        /// </summary>
        public static string Quote(string argument)
        {
            if (argument.Length == 0)
            {
                return "\"\"";
            }
            if (argument.IndexOfAny(new char[] { ' ', '\t', '"' }) < 0)
            {
                return argument;
            }
            StringBuilder sb = new StringBuilder();
            sb.Append('"');
            int backslashes = 0;
            foreach (char c in argument)
            {
                if (c == '\\')
                {
                    backslashes++;
                    continue;
                }
                if (c == '"')
                {
                    sb.Append('\\', backslashes * 2 + 1);
                    sb.Append('"');
                }
                else
                {
                    sb.Append('\\', backslashes);
                    sb.Append(c);
                }
                backslashes = 0;
            }
            sb.Append('\\', backslashes * 2);
            sb.Append('"');
            return sb.ToString();
        }

        /// <summary>
        /// Starts the relaunch when allowed. Returns false, and starts nothing, when not allowed, when there is no target,
        /// or when no launcher is given. The caller closes the current app only after a true result.
        /// </summary>
        public static bool TryRelaunch(bool allowed, bool monoRuntime, string entryLocation, string[] commandLineArgs,
            string monoExecutable, StartProcess start)
        {
            if (!allowed || start == null)
            {
                return false;
            }
            RelaunchPlan plan = BuildPlan(monoRuntime, entryLocation, commandLineArgs, monoExecutable);
            if (plan == null)
            {
                return false;
            }
            ProcessStartInfo info = new ProcessStartInfo(plan.FileName, plan.Arguments);
            info.UseShellExecute = false;
            start(info);
            return true;
        }

        /// <summary>
        /// Reads the running program and arguments, decides with <see cref="BuildCurrentPlan" />, then starts it. A null launcher
        /// uses Process.Start. Call only from an explicit user action (Clear and Restart). When not allowed, it reads nothing
        /// and starts nothing. Returns false, and starts nothing, when no image can be resolved for a bundled ELF.
        /// </summary>
        public static bool TryRelaunchCurrent(bool allowed, StartProcess start)
        {
            if (!allowed)
            {
                return false;
            }
            Assembly entry = Assembly.GetEntryAssembly();
            string location = entry != null ? entry.Location : null;
            bool monoRuntime = IsMonoRuntime();
            bool onDisk = EntryOnDisk(location);
            string image = monoRuntime && !onDisk ? ProcessImagePath() : null;
            RelaunchPlan plan = BuildCurrentPlan(monoRuntime, location, onDisk, image, Environment.GetCommandLineArgs(), "mono");
            if (plan == null)
            {
                return false;
            }
            ProcessStartInfo info = new ProcessStartInfo(plan.FileName, plan.Arguments);
            info.UseShellExecute = false;
            StartProcess launcher = start ?? new StartProcess(DefaultStart);
            launcher(info);
            return true;
        }

        /// <summary>
        /// True when the entry location is an absolute path to an existing file. A bare name (mkbundle) is never counted,
        /// because File.Exists would resolve it against the working directory.
        /// </summary>
        private static bool EntryOnDisk(string location)
        {
            try
            {
                return !string.IsNullOrWhiteSpace(location) && Path.IsPathRooted(location) && File.Exists(location);
            }
            catch (Exception)
            {
                return false;
            }
        }

        [DllImport("libc", EntryPoint = "readlink", SetLastError = true)]
        private static extern IntPtr ReadLink(string path, byte[] buffer, IntPtr bufferSize);

        /// <summary>
        /// Full path of the running image, from readlink("/proc/self/exe"). Mono only (the caller checks). Returns null when
        /// the link cannot be read, is truncated, or names a file that does not exist (for example a " (deleted)" suffix).
        /// argv[0] is not used: it can be a bare name when launched through PATH, and it resolves against the working directory.
        /// Process.MainModule is not used: its behaviour for a mkbundle ELF on Mono is unverified.
        /// </summary>
        private static string ProcessImagePath()
        {
            try
            {
                byte[] buffer = new byte[4096];
                int count = ReadLink("/proc/self/exe", buffer, new IntPtr(buffer.Length)).ToInt32();
                if (count <= 0 || count >= buffer.Length)
                {
                    return null;
                }
                string target = Encoding.UTF8.GetString(buffer, 0, count);
                return File.Exists(target) ? target : null;
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static void DefaultStart(ProcessStartInfo info)
        {
            Process.Start(info);
        }

        private static string FirstWord(string[] commandLineArgs)
        {
            return commandLineArgs != null && commandLineArgs.Length > 0 ? commandLineArgs[0] : null;
        }
    }
}
