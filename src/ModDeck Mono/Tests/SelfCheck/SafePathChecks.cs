#if SELFCHECK
using System;
using System.Collections.Generic;
using System.IO;
using ArisenStudio.Io;

namespace ArisenStudio.Tests.SelfCheck
{
    /// <summary>
    /// Self-checks for <see cref="SafePath" />. Pure path checks: no file or folder is created, read, moved or deleted.
    /// Each case gives its own reason on failure. Not compiled or run when written (no Mono on the drafting host).
    /// Registration: add <c>SafePathChecks.AddTo(cases);</c> to SelfCheckRunner.Run after IntegrationChecks.AddTo, and
    /// add <c>Tests\SelfCheck\SafePathChecks.cs</c> to the csproj.
    /// </summary>
    internal static class SafePathChecks
    {
        // A root that nothing has to exist under: every check here is string work.
        private static readonly string Root = Path.Combine(Path.GetTempPath(), "arisen-safepath-root");

        private static readonly bool CaseInsensitive = Path.DirectorySeparatorChar == '\\';

        public static void AddTo(List<SelfCheckCase> cases)
        {
            cases.Add(new SelfCheckCase("SafePath.ChildPath.ValidNames", ChildPathValidNames));
            cases.Add(new SelfCheckCase("SafePath.ChildPath.DotSegments", ChildPathDotSegments));
            cases.Add(new SelfCheckCase("SafePath.ChildPath.ReservedConsoleAndSuperscriptNames", ChildPathReservedConsoleAndSuperscriptNames));
            cases.Add(new SelfCheckCase("SafePath.ChildPath.DotDotThroughSeparators", ChildPathDotDotThroughSeparators));
            cases.Add(new SelfCheckCase("SafePath.ChildPath.Rooted", ChildPathRooted));
            cases.Add(new SelfCheckCase("SafePath.ChildPath.EmptyAndWhitespace", ChildPathEmptyAndWhitespace));
            cases.Add(new SelfCheckCase("SafePath.ChildPath.TrailingDotsAndSpaces", ChildPathTrailingDotsAndSpaces));
            cases.Add(new SelfCheckCase("SafePath.ChildPath.Backslash", ChildPathBackslash));
            cases.Add(new SelfCheckCase("SafePath.ChildPath.Nul", ChildPathNul));
            cases.Add(new SelfCheckCase("SafePath.ChildPath.InvalidFileNameChars", ChildPathInvalidFileNameChars));
            cases.Add(new SelfCheckCase("SafePath.ChildPath.ColonAndControl", ChildPathColonAndControl));
            cases.Add(new SelfCheckCase("SafePath.ChildPath.DotsInsideAreOrdinary", ChildPathDotsInsideAreOrdinary));
            cases.Add(new SelfCheckCase("SafePath.ChildPath.Unicode", ChildPathUnicode));
            cases.Add(new SelfCheckCase("SafePath.ChildPath.ReservedDeviceNames", ChildPathReservedDeviceNames));
            cases.Add(new SelfCheckCase("SafePath.ChildPath.NoSegments", ChildPathNoSegments));
            cases.Add(new SelfCheckCase("SafePath.ChildPath.NullRoot", ChildPathNullRoot));
            cases.Add(new SelfCheckCase("SafePath.Exception.NamesSegmentNotPath", ExceptionNamesSegmentNotPath));
            cases.Add(new SelfCheckCase("SafePath.IsSafeChildName", IsSafeChildNameTable));
            cases.Add(new SelfCheckCase("SafePath.CleanSegment", CleanSegmentCases));
            cases.Add(new SelfCheckCase("SafePath.EnsureUnderRoot.Boundary", EnsureUnderRootBoundary));
            cases.Add(new SelfCheckCase("SafePath.EnsureUnderRoot.Outside", EnsureUnderRootOutside));
            cases.Add(new SelfCheckCase("SafePath.EnsureUnderRoot.CaseOfRoot", EnsureUnderRootCaseOfRoot));
            cases.Add(new SelfCheckCase("SafePath.SafeEntryPath.Relative", SafeEntryPathRelative));
            cases.Add(new SelfCheckCase("SafePath.SafeEntryPath.SlashKinds", SafeEntryPathSlashKinds));
            cases.Add(new SelfCheckCase("SafePath.SafeEntryPath.DirectoryEntry", SafeEntryPathDirectoryEntry));
            cases.Add(new SelfCheckCase("SafePath.SafeEntryPath.DotDot", SafeEntryPathDotDot));
            cases.Add(new SelfCheckCase("SafePath.SafeEntryPath.Rooted", SafeEntryPathRooted));
            cases.Add(new SelfCheckCase("SafePath.SafeEntryPath.DriveLetter", SafeEntryPathDriveLetter));
            cases.Add(new SelfCheckCase("SafePath.SafeEntryPath.EmptyNames", SafeEntryPathEmptyNames));
            cases.Add(new SelfCheckCase("SafePath.IsSafeToDeleteDirectory.Root", IsSafeToDeleteRoot));
            cases.Add(new SelfCheckCase("SafePath.IsSafeToDeleteDirectory.Parent", IsSafeToDeleteParent));
            cases.Add(new SelfCheckCase("SafePath.IsSafeToDeleteDirectory.Outside", IsSafeToDeleteOutside));
            cases.Add(new SelfCheckCase("SafePath.IsSafeToDeleteDirectory.FileSystemRoot", IsSafeToDeleteFileSystemRoot));
            cases.Add(new SelfCheckCase("SafePath.IsSafeToDeleteDirectory.Home", IsSafeToDeleteHome));
            cases.Add(new SelfCheckCase("SafePath.IsSafeToDeleteDirectory.Child", IsSafeToDeleteChild));
        }

        // ---- helpers ----------------------------------------------------------------------------------------------

        // The call must throw UnsafePathException.
        private static void ExpectUnsafe(Action body, string what)
        {
            try
            {
                body();
            }
            catch (UnsafePathException)
            {
                return;
            }

            SelfCheckAssert.True(false, what + ": expected UnsafePathException");
        }

        // The call must throw UnsafePathException, and its message must name the segment but not the root.
        private static void ExpectUnsafeNaming(Action body, string segment, string what)
        {
            try
            {
                body();
            }
            catch (UnsafePathException ex)
            {
                SelfCheckAssert.True(ex.Message.IndexOf("'" + segment + "'", StringComparison.Ordinal) >= 0, what + " should name the segment: " + ex.Message);
                SelfCheckAssert.True(ex.Message.IndexOf(Root, StringComparison.Ordinal) < 0, what + " must not show the full path: " + ex.Message);
                return;
            }

            SelfCheckAssert.True(false, what + ": expected UnsafePathException");
        }

        // ---- ChildPath --------------------------------------------------------------------------------------------

        private static void ChildPathValidNames()
        {
            SelfCheckAssert.Equal(Path.Combine(Root, "XBOX360", "Trainers", "4D5307E6", "Sample Trainer"), SafePath.ChildPath(Root, "XBOX360", "Trainers", "4D5307E6", "Sample Trainer"), "plain names");
            SelfCheckAssert.Equal(Path.Combine(Root, "a"), SafePath.ChildPath(Root, "a"), "one name");
            SelfCheckAssert.Equal(Path.Combine(Root, "a"), SafePath.ChildPath(Root + Path.DirectorySeparatorChar, "a"), "root with a trailing separator");
        }

        private static void ChildPathDotSegments()
        {
            ExpectUnsafeNaming(() => SafePath.ChildPath(Root, ".."), "..", "'..'");
            ExpectUnsafeNaming(() => SafePath.ChildPath(Root, "Trainers", ".."), "..", "'..' after a valid name");
            ExpectUnsafeNaming(() => SafePath.ChildPath(Root, "."), ".", "'.'");
            ExpectUnsafeNaming(() => SafePath.ChildPath(Root, "a", "."), ".", "'.' after a valid name");
        }

        private static void ChildPathDotDotThroughSeparators()
        {
            ExpectUnsafe(() => SafePath.ChildPath(Root, "../x"), "'../x' in one name");
            ExpectUnsafe(() => SafePath.ChildPath(Root, "a/../.."), "'a/../..' in one name");
            ExpectUnsafe(() => SafePath.ChildPath(Root, "a/b"), "'a/b' in one name");
            ExpectUnsafe(() => SafePath.ChildPath(Root, "..\\x"), "'..\\x' in one name");
            ExpectUnsafe(() => SafePath.ChildPath(Root, "a\\..\\.."), "'a\\..\\..' in one name");
        }

        private static void ChildPathRooted()
        {
            ExpectUnsafe(() => SafePath.ChildPath(Root, "/etc"), "'/etc' as a name");
            ExpectUnsafe(() => SafePath.ChildPath(Root, "\\etc"), "'\\etc' as a name");
            ExpectUnsafe(() => SafePath.ChildPath(Root, "C:x"), "'C:x' as a name");
        }

        private static void ChildPathEmptyAndWhitespace()
        {
            ExpectUnsafe(() => SafePath.ChildPath(Root, (string)null), "null name");
            ExpectUnsafe(() => SafePath.ChildPath(Root, string.Empty), "empty name");
            ExpectUnsafe(() => SafePath.ChildPath(Root, "   "), "white-space name");
            ExpectUnsafe(() => SafePath.ChildPath(Root, "\t"), "tab name");
        }

        private static void ChildPathTrailingDotsAndSpaces()
        {
            // Only dots and spaces: refused. Windows would reduce these to nothing or to '.'.
            ExpectUnsafe(() => SafePath.ChildPath(Root, "..."), "'...'");
            ExpectUnsafe(() => SafePath.ChildPath(Root, " .. "), "' .. '");
            ExpectUnsafe(() => SafePath.ChildPath(Root, ". ."), "'. .'");
            ExpectUnsafe(() => SafePath.ChildPath(Root, " . "), "' . '");

            // A name with other characters: accepted, trailing dot or space included (a collision on Windows, not an escape).
            SafePath.ChildPath(Root, "Game.");
            SafePath.ChildPath(Root, "Game ");
            SafePath.ChildPath(Root, "ok...");
        }

        private static void ChildPathBackslash()
        {
            // Refused on Linux too: a backslash is a separator on Windows, and a remote name must not depend on the platform.
            ExpectUnsafe(() => SafePath.ChildPath(Root, "a\\b"), "'a\\b' on this platform");
            ExpectUnsafe(() => SafePath.ChildPath(Root, "\\"), "'\\' alone");
        }

        private static void ChildPathNul()
        {
            ExpectUnsafe(() => SafePath.ChildPath(Root, "a\0b"), "NUL inside a name");
            ExpectUnsafe(() => SafePath.ChildPath(Root, "\0"), "NUL alone");
        }

        private static void ChildPathInvalidFileNameChars()
        {
            foreach (char c in Path.GetInvalidFileNameChars())
            {
                char bad = c;
                ExpectUnsafe(() => SafePath.ChildPath(Root, "a" + bad + "b"), "invalid file name character " + (int)bad);
            }
        }

        private static void ChildPathColonAndControl()
        {
            ExpectUnsafe(() => SafePath.ChildPath(Root, "a:b"), "colon inside a name");
            ExpectUnsafe(() => SafePath.ChildPath(Root, "C:"), "drive-letter form");
            ExpectUnsafe(() => SafePath.ChildPath(Root, "a\u0001b"), "control character");
            ExpectUnsafe(() => SafePath.ChildPath(Root, "a\nb"), "line feed");
        }

        private static void ChildPathDotsInsideAreOrdinary()
        {
            // '...ok' is not dot-only: it has letters, so it is an ordinary name. Decided in SafePath's notes.
            SelfCheckAssert.Equal(Path.Combine(Root, "...ok"), SafePath.ChildPath(Root, "...ok"), "'...ok'");
            SafePath.ChildPath(Root, "a.b");
            SafePath.ChildPath(Root, "v1.0");
            SafePath.ChildPath(Root, "Mod..Pack");
            SafePath.ChildPath(Root, "Game (USA)");

            // On Linux a question mark is an ordinary character, as it was before; on Windows it is not allowed.
            if (!CaseInsensitive)
            {
                SafePath.ChildPath(Root, "a?b");
            }
        }

        private static void ChildPathUnicode()
        {
            SafePath.ChildPath(Root, "Café");
            SafePath.ChildPath(Root, "ゲーム");
            SafePath.ChildPath(Root, "Ünïcödé 日本");

            // Full-width full stops are not the ASCII dot, so they are an ordinary name, not a dot segment.
            SafePath.ChildPath(Root, "\uFF0E\uFF0E");
        }

        private static void ChildPathReservedDeviceNames()
        {
            ExpectUnsafe(() => SafePath.ChildPath(Root, "CON"), "CON");
            ExpectUnsafe(() => SafePath.ChildPath(Root, "con"), "con");
            ExpectUnsafe(() => SafePath.ChildPath(Root, "NUL.txt"), "NUL.txt");
            ExpectUnsafe(() => SafePath.ChildPath(Root, "COM1"), "COM1");
            ExpectUnsafe(() => SafePath.ChildPath(Root, "LPT9 "), "LPT9 with a trailing space");

            SafePath.ChildPath(Root, "CONSOLE");
            SafePath.ChildPath(Root, "COM10");
            SafePath.ChildPath(Root, "Console Pro");
        }

        // D-06: the console device names and the superscript COM/LPT names are refused on Linux too. Only names were added.
        private static void ChildPathReservedConsoleAndSuperscriptNames()
        {
            ExpectUnsafe(() => SafePath.ChildPath(Root, "CONIN$"), "CONIN$");
            ExpectUnsafe(() => SafePath.ChildPath(Root, "conout$.txt"), "conout$.txt (case-insensitive, with extension)");
            ExpectUnsafe(() => SafePath.ChildPath(Root, "COM\u00B9"), "COM superscript one");
            ExpectUnsafe(() => SafePath.ChildPath(Root, "LPT\u00B2.log"), "LPT superscript two with extension");
            ExpectUnsafe(() => SafePath.ChildPath(Root, "COM\u00B3 "), "COM superscript three with trailing space");

            // Unchanged inputs stay allowed.
            SafePath.ChildPath(Root, "CONIN");
            SafePath.ChildPath(Root, "CONOUT$ext");
            SafePath.ChildPath(Root, "COM10");
        }

        private static void ChildPathNoSegments()
        {
            ExpectUnsafe(() => SafePath.ChildPath(Root), "no segments");
            ExpectUnsafe(() => SafePath.ChildPath(Root, new string[0]), "empty segment array");
        }

        private static void ChildPathNullRoot()
        {
            bool threw = false;
            try
            {
                SafePath.ChildPath(null, "a");
            }
            catch (ArgumentNullException)
            {
                threw = true;
            }

            SelfCheckAssert.True(threw, "a null root should throw ArgumentNullException");
        }

        private static void ExceptionNamesSegmentNotPath()
        {
            UnsafePathException caught = null;
            try
            {
                SafePath.ChildPath(Root, "Trainers", "..");
            }
            catch (UnsafePathException ex)
            {
                caught = ex;
            }

            SelfCheckAssert.NotNull(caught, "the exception");
            SelfCheckAssert.True(caught is ArgumentException, "UnsafePathException should be an ArgumentException");
            SelfCheckAssert.True(caught.Message.IndexOf("'..'", StringComparison.Ordinal) >= 0, "the message should name '..': " + caught.Message);
            SelfCheckAssert.True(caught.Message.IndexOf(Root, StringComparison.Ordinal) < 0, "the message must not show the root: " + caught.Message);
            SelfCheckAssert.True(caught.Message.IndexOf("Trainers", StringComparison.Ordinal) < 0, "the message should name only the bad segment: " + caught.Message);
        }

        private static void IsSafeChildNameTable()
        {
            SelfCheckAssert.True(SafePath.IsSafeChildName("a.b"), "a.b");
            SelfCheckAssert.True(SafePath.IsSafeChildName("...ok"), "...ok");
            SelfCheckAssert.True(SafePath.IsSafeChildName("Café 日本"), "unicode");
            SelfCheckAssert.True(SafePath.IsSafeChildName("Game."), "trailing dot");
            SelfCheckAssert.True(!SafePath.IsSafeChildName(null), "null");
            SelfCheckAssert.True(!SafePath.IsSafeChildName(""), "empty");
            SelfCheckAssert.True(!SafePath.IsSafeChildName(" "), "space");
            SelfCheckAssert.True(!SafePath.IsSafeChildName(".."), "..");
            SelfCheckAssert.True(!SafePath.IsSafeChildName("."), ".");
            SelfCheckAssert.True(!SafePath.IsSafeChildName("..."), "...");
            SelfCheckAssert.True(!SafePath.IsSafeChildName("a/b"), "a/b");
            SelfCheckAssert.True(!SafePath.IsSafeChildName("a\\b"), "a\\b");
            SelfCheckAssert.True(!SafePath.IsSafeChildName("C:x"), "C:x");
            SelfCheckAssert.True(!SafePath.IsSafeChildName("a\0b"), "NUL");
            SelfCheckAssert.True(!SafePath.IsSafeChildName("CON"), "CON");
        }

        private static void CleanSegmentCases()
        {
            SelfCheckAssert.Equal("ab", SafePath.CleanSegment("a/b"), "slash");
            SelfCheckAssert.Equal("ab", SafePath.CleanSegment("a\\b"), "backslash");
            SelfCheckAssert.Equal("Call of Duty MW", SafePath.CleanSegment("Call of Duty: MW"), "colon");
            SelfCheckAssert.Equal("a", SafePath.CleanSegment("a\u0001"), "control character");
            SelfCheckAssert.Equal("..", SafePath.CleanSegment(".."), "dots are kept, so a dot-only name is still refused later");
            SelfCheckAssert.Equal(string.Empty, SafePath.CleanSegment(null), "null");

            // What the call sites pass on, the result must be accepted by ChildPath.
            SafePath.ChildPath(Root, SafePath.CleanSegment("Call of Duty: MW"));
            ExpectUnsafe(() => SafePath.ChildPath(Root, SafePath.CleanSegment("..")), "CleanSegment of '..' then ChildPath");
        }

        // ---- EnsureUnderRoot --------------------------------------------------------------------------------------

        private static void EnsureUnderRootBoundary()
        {
            SelfCheckAssert.Equal(Path.Combine(Root, "x"), SafePath.EnsureUnderRoot(Root, Root + "/x"), "child of root");
            SelfCheckAssert.Equal(Path.Combine(Root, "x"), SafePath.EnsureUnderRoot(Root + "/", Root + "/x"), "root with a trailing separator");
            ExpectUnsafe(() => SafePath.EnsureUnderRoot(Root, Root), "the root itself");
            ExpectUnsafe(() => SafePath.EnsureUnderRoot(Root, Root + "/"), "the root with a trailing separator");
        }

        private static void EnsureUnderRootOutside()
        {
            // A sibling that shares the prefix is not inside: the boundary is a separator, not a string prefix.
            ExpectUnsafe(() => SafePath.EnsureUnderRoot(Root, Root + "-other/x"), "sibling with the same prefix");
            ExpectUnsafe(() => SafePath.EnsureUnderRoot(Root, Root + "/../x"), "'..' that leaves the root");
            ExpectUnsafe(() => SafePath.EnsureUnderRoot(Root, Path.GetDirectoryName(Root)), "the parent of the root");
        }

        private static void EnsureUnderRootCaseOfRoot()
        {
            // Windows ignores case, so the same folder written in capitals is inside. Linux compares case, so it is not.
            string upper = Root.ToUpperInvariant() + "/x";
            string upperRoot = Root.ToUpperInvariant();
            if (CaseInsensitive)
            {
                SafePath.EnsureUnderRoot(Root, upper);
                SafePath.EnsureUnderRoot(upperRoot, Root + "/x");
            }
            else
            {
                ExpectUnsafe(() => SafePath.EnsureUnderRoot(Root, upper), "capitalised path on a case-sensitive system");
                ExpectUnsafe(() => SafePath.EnsureUnderRoot(upperRoot, Root + "/x"), "capitalised root on a case-sensitive system");
            }
        }

        // ---- SafeEntryPath ----------------------------------------------------------------------------------------

        private static void SafeEntryPathRelative()
        {
            SelfCheckAssert.Equal(Path.Combine(Root, "Trainers", "file.txt"), SafePath.SafeEntryPath(Root, "Trainers/file.txt"), "relative entry");
        }

        private static void SafeEntryPathSlashKinds()
        {
            SelfCheckAssert.Equal(Path.Combine(Root, "a", "b", "c.txt"), SafePath.SafeEntryPath(Root, "a\\b\\c.txt"), "backslash entry");
            SelfCheckAssert.Equal(Path.Combine(Root, "a", "b", "c.txt"), SafePath.SafeEntryPath(Root, "a/b\\c.txt"), "mixed entry");
        }

        private static void SafeEntryPathDirectoryEntry()
        {
            SelfCheckAssert.Equal(Path.Combine(Root, "dir"), SafePath.SafeEntryPath(Root, "dir/"), "folder entry with a slash");
            SelfCheckAssert.Equal(Path.Combine(Root, "dir"), SafePath.SafeEntryPath(Root, "dir\\"), "folder entry with a backslash");
        }

        private static void SafeEntryPathDotDot()
        {
            ExpectUnsafe(() => SafePath.SafeEntryPath(Root, "../x"), "../x");
            ExpectUnsafe(() => SafePath.SafeEntryPath(Root, "a/../../x"), "a/../../x");
            ExpectUnsafe(() => SafePath.SafeEntryPath(Root, ".."), "..");
            ExpectUnsafe(() => SafePath.SafeEntryPath(Root, "a/.."), "a/..");
            ExpectUnsafe(() => SafePath.SafeEntryPath(Root, "..\\x"), "..\\x");
            ExpectUnsafe(() => SafePath.SafeEntryPath(Root, "a\\..\\..\\x"), "a\\..\\..\\x");
            ExpectUnsafe(() => SafePath.SafeEntryPath(Root, "./x"), "./x (dot segment)");
        }

        private static void SafeEntryPathRooted()
        {
            ExpectUnsafe(() => SafePath.SafeEntryPath(Root, "/etc/passwd"), "/etc/passwd");
            ExpectUnsafe(() => SafePath.SafeEntryPath(Root, "\\\\server\\share\\x"), "UNC form");
            ExpectUnsafe(() => SafePath.SafeEntryPath(Root, "\\x"), "\\x");
            ExpectUnsafe(() => SafePath.SafeEntryPath(Root, "/"), "/");
        }

        private static void SafeEntryPathDriveLetter()
        {
            ExpectUnsafe(() => SafePath.SafeEntryPath(Root, "C:/x"), "C:/x");
            ExpectUnsafe(() => SafePath.SafeEntryPath(Root, "C:\\x"), "C:\\x");
            ExpectUnsafe(() => SafePath.SafeEntryPath(Root, "c:x"), "c:x");
            ExpectUnsafe(() => SafePath.SafeEntryPath(Root, "C:"), "C:");
        }

        private static void SafeEntryPathEmptyNames()
        {
            ExpectUnsafe(() => SafePath.SafeEntryPath(Root, string.Empty), "empty entry");
            ExpectUnsafe(() => SafePath.SafeEntryPath(Root, "a//b"), "empty middle segment");
            bool threw = false;
            try
            {
                SafePath.SafeEntryPath(Root, null);
            }
            catch (ArgumentNullException)
            {
                threw = true;
            }

            SelfCheckAssert.True(threw, "a null entry name should throw ArgumentNullException");
        }

        // ---- IsSafeToDeleteDirectory ------------------------------------------------------------------------------

        private static void IsSafeToDeleteRoot()
        {
            SelfCheckAssert.True(!SafePath.IsSafeToDeleteDirectory(Root, Root), "the root itself");
            SelfCheckAssert.True(!SafePath.IsSafeToDeleteDirectory(Root, Root + "/"), "the root with a trailing separator");
        }

        private static void IsSafeToDeleteParent()
        {
            SelfCheckAssert.True(!SafePath.IsSafeToDeleteDirectory(Root, Path.GetDirectoryName(Root)), "the parent of the root");
        }

        private static void IsSafeToDeleteOutside()
        {
            SelfCheckAssert.True(!SafePath.IsSafeToDeleteDirectory(Root, Root + "/../x"), "'..' that leaves the root");
            SelfCheckAssert.True(!SafePath.IsSafeToDeleteDirectory(Root, Root + "-other"), "sibling with the same prefix");
        }

        private static void IsSafeToDeleteFileSystemRoot()
        {
            string fsRoot = Path.GetPathRoot(Root);
            SelfCheckAssert.True(!SafePath.IsSafeToDeleteDirectory(fsRoot, fsRoot), "the file system root as root and path");
            SelfCheckAssert.True(!SafePath.IsSafeToDeleteDirectory(Root, fsRoot), "the file system root under a root");
        }

        private static void IsSafeToDeleteHome()
        {
            string fsRoot = Path.GetPathRoot(Root);
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

            // With no home folder found, the guard refuses everything. With one, the home folder and its parents are refused.
            SelfCheckAssert.True(!SafePath.IsSafeToDeleteDirectory(fsRoot, string.IsNullOrWhiteSpace(home) ? "x" : home), "the home folder");
            if (!string.IsNullOrWhiteSpace(home))
            {
                string parent = Path.GetDirectoryName(home.TrimEnd(Path.DirectorySeparatorChar));
                if (!string.IsNullOrEmpty(parent) && parent.Length < home.TrimEnd(Path.DirectorySeparatorChar).Length)
                {
                    SelfCheckAssert.True(!SafePath.IsSafeToDeleteDirectory(fsRoot, parent), "a parent of the home folder");
                }

                if (home.Length > Path.GetPathRoot(home).Length)
                {
                    SelfCheckAssert.True(SafePath.IsSafeToDeleteDirectory(fsRoot, Path.Combine(home, "Downloads", "x")), "a folder inside the home folder");
                }
            }
        }

        private static void IsSafeToDeleteChild()
        {
            string child = Path.Combine(Root, "XBOX360", "Trainers", "4D5307E6");
            SelfCheckAssert.True(SafePath.IsSafeToDeleteDirectory(Root, child), "a trainer folder inside the root");
            SelfCheckAssert.True(SafePath.IsSafeToDeleteDirectory(Root, child + Path.DirectorySeparatorChar), "the same folder with a trailing separator");
        }
    }
}
#endif
