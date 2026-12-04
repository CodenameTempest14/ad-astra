using AdAstra.Application.Accounts;
using AdAstra.Domain;
using Xunit;

namespace AdAstra.UnitTests.Application;

/// <summary>
/// P04-UI-02c: the signed-in person the sidebar shows. The session keeps the whole <see cref="SignedInUser"/> (name for the
/// sidebar), clears it on sign-out and announces both changes; the role label is the highest role.
/// </summary>
[Trait("Category", "Fast")]
public sealed class CurrentSessionTests
{
    private static SignedInUser User(params Role[] roles) =>
        new(7, "ada.admin", "Ada Admin", roles.ToHashSet(), MustChangePassword: false);

    [Fact]
    public void Signing_in_keeps_the_user_and_the_actor_and_announces_it()
    {
        var session = new CurrentSession();
        var changes = 0;
        session.Changed += () => changes++;

        session.SignIn(User(Role.Teacher));

        Assert.Equal("Ada Admin", session.User?.DisplayName);
        Assert.Equal(7, session.Actor?.UserId);
        Assert.Equal(1, changes);
    }

    [Fact]
    public void Signing_out_clears_the_user_and_the_actor_and_announces_it()
    {
        var session = new CurrentSession();
        session.SignIn(User(Role.Teacher));
        var changes = 0;
        session.Changed += () => changes++;

        session.SignOut();

        Assert.Null(session.User);
        Assert.Null(session.Actor);
        Assert.Equal(1, changes);
    }

    [Theory]
    [InlineData("Administrator", Role.Teacher, Role.Administrator)]
    [InlineData("Teacher", Role.Teacher)]
    [InlineData("Student", Role.Student)]
    public void The_role_label_is_the_highest_role(string expected, params Role[] roles)
        => Assert.Equal(expected, RoleRules.Label(roles.ToHashSet()));
}
