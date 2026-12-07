// SPDX-FileCopyrightText: 2026 Gli autori di Bus Roma
// SPDX-License-Identifier: AGPL-3.0-or-later

using AtacMonitor.Api;

namespace AtacMonitor.Tests;

public class AdminRulesTests
{
    [Fact]
    public void CanPromoteAnotherUser() =>
        Assert.Null(AdminRules.CheckSetAdmin(self: false, currentlyAdmin: false, makeAdmin: true, adminCount: 1));

    [Fact]
    public void CanDemoteAnotherAdminWhenOthersRemain() =>
        Assert.Null(AdminRules.CheckSetAdmin(self: false, currentlyAdmin: true, makeAdmin: false, adminCount: 2));

    [Fact]
    public void CannotDemoteSelf() =>
        Assert.NotNull(AdminRules.CheckSetAdmin(self: true, currentlyAdmin: true, makeAdmin: false, adminCount: 3));

    [Fact]
    public void CannotDemoteLastAdmin() =>
        Assert.NotNull(AdminRules.CheckSetAdmin(self: false, currentlyAdmin: true, makeAdmin: false, adminCount: 1));

    [Fact]
    public void NoChangeIsAlwaysAllowed() =>
        Assert.Null(AdminRules.CheckSetAdmin(self: true, currentlyAdmin: true, makeAdmin: true, adminCount: 1));

    [Theory]
    [InlineData(true, false)]
    [InlineData(true, true)]
    [InlineData(false, true)]
    public void DeleteIsRefusedForSelfAndAdmins(bool self, bool targetIsAdmin) =>
        Assert.NotNull(AdminRules.CheckDelete(self, targetIsAdmin));

    [Fact]
    public void DeleteIsAllowedForOtherUsers() =>
        Assert.Null(AdminRules.CheckDelete(self: false, targetIsAdmin: false));
}
