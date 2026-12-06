// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Security.AccessControl;
using System.Security.Principal;

namespace PuddleJumper.Core.Tests;

/// <summary>
/// What a replaced settings file or country list must still be afterwards (sgc-labs/PuddleJumper#7): owned by Administrators, changeable by administrators alone, and with exactly the permissions
/// it had before, which are the folder's, so the proxy's service account can still read it. A test that only compares the bytes would pass for a file the proxy can no longer open.
/// </summary>
internal static class ReplacedFileRights
{
    /// <summary>The file's permissions (not its owner) as Windows writes them.</summary>
    public static string Dacl(string path) => new FileInfo(path).GetAccessControl(AccessControlSections.Access).GetSecurityDescriptorSddlForm(AccessControlSections.Access);

    /// <summary>Fails unless the file is administrator-only, owned by Administrators, carries <paramref name="daclBefore"/> unchanged, and lets <paramref name="serviceSid"/> read it.</summary>
    public static void AssertUnchangedAndReadableBy(string path, string daclBefore, string serviceSid)
    {
        Assert.Null(AdminOnly.Check(path));
        FileSecurity security = new FileInfo(path).GetAccessControl(AccessControlSections.Access | AccessControlSections.Owner);
        Assert.Equal(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null), security.GetOwner(typeof(SecurityIdentifier)));
        Assert.Equal(daclBefore, Dacl(path));   // the replaced file inherited the folder's permissions again, as the one it replaced had
        Assert.Contains(security.GetAccessRules(includeExplicit: true, includeInherited: true, typeof(SecurityIdentifier)).Cast<FileSystemAccessRule>(),
            r => r.IdentityReference.Value == serviceSid && r.AccessControlType == AccessControlType.Allow && r.FileSystemRights.HasFlag(FileSystemRights.ReadData));
    }
}
