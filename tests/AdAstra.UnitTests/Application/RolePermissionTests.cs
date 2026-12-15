using AdAstra.Application.Accounts;
using AdAstra.Domain;
using Xunit;

namespace AdAstra.UnitTests.Application;

/// <summary>
/// P04-03a / P04-04: which role combinations an account may hold (D-007) and which permission each role grants.
/// Pure rules, no database. The services enforce them; these tests pin the table itself.
/// </summary>
[Trait("Category", "Fast")]
public class RolePermissionTests
{
    // ---- D-007 role combinations -------------------------------------------------------------------

    [Theory]
    [InlineData(new[] { Role.Student })]
    [InlineData(new[] { Role.Teacher })]
    [InlineData(new[] { Role.Teacher, Role.Administrator })]
    [InlineData(new[] { Role.Administrator, Role.Teacher })]   // order doesn't matter
    public void The_three_allowed_combinations_are_accepted(Role[] roles) =>
        Assert.True(RoleRules.IsAllowedCombination(roles));

    [Theory]
    [InlineData(new Role[0])]                                          // no role at all
    [InlineData(new[] { Role.Administrator })]                         // an administrator is also a teacher (D-007)
    [InlineData(new[] { Role.Student, Role.Teacher })]
    [InlineData(new[] { Role.Student, Role.Administrator })]
    [InlineData(new[] { Role.Student, Role.Teacher, Role.Administrator })]
    public void Every_other_combination_is_refused(Role[] roles) =>
        Assert.False(RoleRules.IsAllowedCombination(roles));

    [Fact]
    public void A_role_listed_twice_does_not_make_a_different_combination() =>
        Assert.True(RoleRules.IsAllowedCombination([Role.Teacher, Role.Teacher]));

    // ---- role -> permission table -----------------------------------------------------------------

    private static Actor ActorWith(params Role[] roles) => new(1, new HashSet<Role>(roles));

    [Fact]
    public void Every_signed_in_role_may_change_its_own_password()
    {
        Assert.True(ActorWith(Role.Student).Can(Permission.ChangeOwnPassword));
        Assert.True(ActorWith(Role.Teacher).Can(Permission.ChangeOwnPassword));
        Assert.True(ActorWith(Role.Teacher, Role.Administrator).Can(Permission.ChangeOwnPassword));
    }

    [Theory]
    [InlineData(Permission.ManageAccounts)]
    [InlineData(Permission.ManageSystemSettings)]
    [InlineData(Permission.ManageBackups)]
    [InlineData(Permission.ManageAcademicStructure)]
    [InlineData(Permission.ImportClassLists)]
    [InlineData(Permission.ViewAuditLog)]
    [InlineData(Permission.ManageLabPcs)]
    public void Administrator_permissions_belong_to_the_administrator_role_only(Permission permission)
    {
        Assert.False(ActorWith(Role.Student).Can(permission));
        Assert.False(ActorWith(Role.Teacher).Can(permission));
        Assert.True(ActorWith(Role.Teacher, Role.Administrator).Can(permission));
    }

    [Fact]
    public void Only_teachers_may_view_their_own_classes()
    {
        Assert.False(ActorWith(Role.Student).Can(Permission.ViewOwnClasses));
        Assert.True(ActorWith(Role.Teacher).Can(Permission.ViewOwnClasses));
        Assert.True(ActorWith(Role.Teacher, Role.Administrator).Can(Permission.ViewOwnClasses));
        Assert.False(ActorWith().Can(Permission.ViewOwnClasses));
    }

    [Fact]
    public void Only_students_may_take_assessments()
    {
        Assert.True(ActorWith(Role.Student).Can(Permission.TakeAssessments));
        Assert.False(ActorWith(Role.Teacher).Can(Permission.TakeAssessments));
        Assert.False(ActorWith(Role.Teacher, Role.Administrator).Can(Permission.TakeAssessments));
        Assert.False(ActorWith(Role.Administrator).Can(Permission.TakeAssessments));
    }

    [Fact]
    public void An_actor_with_no_roles_can_do_nothing() =>
        Assert.All(Enum.GetValues<Permission>(), p => Assert.False(ActorWith().Can(p)));

    [Fact]
    public void A_signed_in_user_becomes_an_actor_with_the_same_id_and_roles()
    {
        var user = new SignedInUser(7, "t1", "Sample Teacher", new HashSet<Role> { Role.Teacher }, false);

        var actor = Actor.From(user);

        Assert.Equal(7, actor.UserId);
        Assert.Equal([Role.Teacher], actor.Roles);
    }
}
