using AdAstra.Application.Accounts;
using AdAstra.Domain;
using Xunit;

namespace AdAstra.UnitTests.Application;

/// <summary>P05-01: the four assessment-builder permissions belong to teachers (and so to an administrator, who is also a teacher, D-007), never to students.</summary>
[Trait("Category", "Fast")]
public class AssessmentPermissionTests
{
    private static Actor ActorWith(params Role[] roles) => new(1, new HashSet<Role>(roles));

    public static TheoryData<Permission> BuilderPermissions => new()
    {
        Permission.ManageQuestions,
        Permission.ManageAssessments,
        Permission.PublishAssessment,
        Permission.ViewQuestionBank,
    };

    [Theory]
    [MemberData(nameof(BuilderPermissions))]
    public void A_teacher_has_every_builder_permission(Permission permission)
    {
        Assert.True(ActorWith(Role.Teacher).Can(permission));
        Assert.True(ActorWith(Role.Teacher, Role.Administrator).Can(permission));
    }

    [Theory]
    [MemberData(nameof(BuilderPermissions))]
    public void A_student_has_no_builder_permission(Permission permission) =>
        Assert.False(ActorWith(Role.Student).Can(permission));
}
