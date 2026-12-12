#if SELFCHECK
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using ArisenStudio.Forms.Pages;
using ArisenStudio.Services;
using ArisenStudio.Services.Adapters;
using ArisenStudio.Services.Extra;

namespace ArisenStudio.Tests.SelfCheck
{
    /// <summary>
    /// Self-checks for the PS3 file manager write path. Every case runs with no FTP client (the client provider returns
    /// null), so no socket is opened and no file is written: each write must fail with InvalidOperationException before
    /// any network call. The one exception is the RenameAsync check, which throws ArgumentException before any call.
    /// Not covered, needs hardware: a real upload, download, delete, rename or folder create on a PS3 (unverified: needs
    /// hardware). Not compiled or run when written (no Mono on the drafting host).
    /// Registration: add <c>ConsoleFileWriteChecks.AddTo(cases);</c> to SelfCheckRunner.Run after Ps3FollowupChecks.AddTo,
    /// and add <c>Tests\SelfCheck\ConsoleFileWriteChecks.cs</c> to the csproj.
    /// </summary>
    internal static class ConsoleFileWriteChecks
    {
        public static void AddTo(List<SelfCheckCase> cases)
        {
            cases.Add(new SelfCheckCase("ConsoleFileWrite.NoFileServiceWhenDisconnected", NoFileServiceWhenDisconnected));
            cases.Add(new SelfCheckCase("ConsoleFileWrite.DeleteFailsWithoutSession", DeleteFailsWithoutSession));
            cases.Add(new SelfCheckCase("ConsoleFileWrite.RenameFailsWithoutSession", RenameFailsWithoutSession));
            cases.Add(new SelfCheckCase("ConsoleFileWrite.CreateFolderFailsWithoutSession", CreateFolderFailsWithoutSession));
            cases.Add(new SelfCheckCase("ConsoleFileWrite.UploadFailsWithoutSession", UploadFailsWithoutSession));
            cases.Add(new SelfCheckCase("ConsoleFileWrite.RenameRejectsPathAsName", RenameRejectsPathAsName));
            cases.Add(new SelfCheckCase("ConsoleFileWrite.RemoteGuardOffByDefault", RemoteGuardOffByDefault));
            cases.Add(new SelfCheckCase("ConsoleFileWrite.RemoteGuardRefusesShallowWhenOn", RemoteGuardRefusesShallowWhenOn));
            cases.Add(new SelfCheckCase("ConsoleFileWrite.RemoteGuardAllowsFolderUnderGameWhenOn", RemoteGuardAllowsFolderUnderGameWhenOn));
        }

        // A service whose FTP client is always missing. Every write reaches the "no connection" check and stops there.
        private static Ps3ConsoleFileService NoClientService()
        {
            return new Ps3ConsoleFileService(new FtpService(() => null, null), () => null, new AdapterContext());
        }

        private static void NoFileServiceWhenDisconnected()
        {
            WebManConsoleConnection connection = new WebManConsoleConnection(null, new Ps3FtpSession());
            if (connection.IsConnected)
            {
                throw new SelfCheckFailure("A new connection reports connected.");
            }
            if (connection.FileService != null)
            {
                throw new SelfCheckFailure("FileService is not null while disconnected.");
            }
        }

        private static void DeleteFailsWithoutSession()
        {
            ExpectFault(NoClientService().DeleteAsync("/dev_hdd0/game/BLUS30001", true), typeof(InvalidOperationException), "Delete folder");
            ExpectFault(NoClientService().DeleteAsync("/dev_hdd0/game/BLUS30001/PARAM.SFO", false), typeof(InvalidOperationException), "Delete file");
        }

        private static void RenameFailsWithoutSession()
        {
            ExpectFault(() => NoClientService().RenameAsync("/dev_hdd0/game/BLUS30001", "BLUS30002", true), typeof(InvalidOperationException), "Rename folder");
        }

        private static void CreateFolderFailsWithoutSession()
        {
            ExpectFault(NoClientService().CreateFolderAsync("/dev_hdd0/game/NEWFOLDER"), typeof(InvalidOperationException), "Create folder");
        }

        private static void UploadFailsWithoutSession()
        {
            ExpectFault(NoClientService().UploadAsync("local.bin", false, "/dev_hdd0/game/BLUS30001/"), typeof(InvalidOperationException), "Upload file");
        }

        private static void RenameRejectsPathAsName()
        {
            try
            {
                NoClientService().RenameAsync("/dev_hdd0/game/BLUS30001", "a/b", true);
            }
            catch (ArgumentException)
            {
                return;
            }
            throw new SelfCheckFailure("RenameAsync accepted a name with a slash.");
        }

        private static void RemoteGuardOffByDefault()
        {
            RemoteEntryGuard guard = new RemoteEntryGuard(NoClientService(), false);
            ExpectFault(guard.DeleteAsync("/dev_hdd0/game", true), typeof(InvalidOperationException), "Guard off, shallow delete");
        }

        private static void RemoteGuardRefusesShallowWhenOn()
        {
            RemoteEntryGuard guard = new RemoteEntryGuard(NoClientService(), true);
            try
            {
                guard.DeleteAsync("/dev_hdd0/game", true);
            }
            catch (ArgumentException)
            {
                return;
            }
            throw new SelfCheckFailure("Guard on did not refuse /dev_hdd0/game.");
        }

        private static void RemoteGuardAllowsFolderUnderGameWhenOn()
        {
            RemoteEntryGuard guard = new RemoteEntryGuard(NoClientService(), true);
            ExpectFault(guard.DeleteAsync("/dev_hdd0/game/BLUS30001", true), typeof(InvalidOperationException), "Guard on, game folder delete");
        }

        // Same check for a call that may throw synchronously (RenameAsync does, while its client getter throws). The call runs
        // inside the try, so a synchronous throw of the expected type passes, and any other synchronous throw is a failure.
        private static void ExpectFault(Func<Task> call, Type expected, string what)
        {
            Task task;
            try
            {
                task = call();
            }
            catch (Exception ex)
            {
                if (expected.IsInstanceOfType(ex))
                {
                    return;
                }
                throw new SelfCheckFailure(what + " threw " + ex.GetType().Name + " synchronously, expected " + expected.Name + ".");
            }
            ExpectFault(task, expected, what);
        }

        // The task must fault with the expected exception type. The fault comes from the missing client, not from a network call.
        private static void ExpectFault(Task task, Type expected, string what)
        {
            try
            {
                task.Wait();
            }
            catch (AggregateException ex)
            {
                if (ex.InnerException != null && expected.IsInstanceOfType(ex.InnerException))
                {
                    return;
                }
                string found = ex.InnerException == null ? "no inner exception" : ex.InnerException.GetType().Name;
                throw new SelfCheckFailure(what + " faulted with " + found + ", expected " + expected.Name + ".");
            }
            throw new SelfCheckFailure(what + " completed without a fault.");
        }
    }
}
#endif
