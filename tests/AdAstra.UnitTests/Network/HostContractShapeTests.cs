using System.Reflection;
using System.Text.RegularExpressions;
using AdAstra.Application.Assessments;
using AdAstra.Application.Network;
using Xunit;

namespace AdAstra.UnitTests.Network;

/// <summary>
/// D-049, the shape half of the hidden-data contract: what a lab PC can receive is limited by the TYPES the host may
/// send. Every <see cref="IHostResponse"/> is walked member by member; it may hold only plain values, enums, lists and
/// other contract records, plus the student filter's own output (<see cref="StudentTestView"/>). A domain entity
/// (<c>TestCase</c>, <c>AssessmentTestCase</c>, <c>Question</c>), a teacher's view (<c>TestCaseView</c>,
/// <c>AssessmentPreview</c>) or a bare <c>object</c> could carry a hidden test or the reference solution, so it fails
/// here before any endpoint is written. The sentinel half (real data through the projection) is
/// <c>HiddenDataContractTests</c> in the integration tests.
/// </summary>
[Trait("Category", "Fast")]
public sealed class HostContractShapeTests
{
    private static readonly Assembly Contracts = typeof(IHostResponse).Assembly;

    /// <summary>Leaf types a response may hold: they carry a value, never a nested object.</summary>
    private static readonly HashSet<Type> Plain =
    [
        typeof(string), typeof(bool), typeof(int), typeof(long), typeof(decimal), typeof(double),
        typeof(Guid), typeof(DateTime), typeof(TimeSpan),
    ];

    /// <summary>Records outside the network folder a response may hold: only the student filter's output (D-049).</summary>
    private static readonly HashSet<Type> StudentFilterOutput = [typeof(StudentTestView), typeof(StudentTestCase)];

    /// <summary>
    /// Member names that would mean a hidden test or a solution is on its way out. A count of hidden tests is allowed
    /// (the student sees "3 hidden tests"), nothing else named "hidden" is.
    /// </summary>
    private static readonly Regex ForbiddenName = new("Solution|Hidden(?!Count$|Total$|Passed$)|IsHidden|Secret|Password", RegexOptions.IgnoreCase);

    public static TheoryData<Type> ResponseTypes()
    {
        var data = new TheoryData<Type>();
        foreach (var t in AllResponseTypes()) data.Add(t);
        return data;
    }

    internal static IReadOnlyList<Type> AllResponseTypes() =>
        Contracts.GetTypes().Where(t => typeof(IHostResponse).IsAssignableFrom(t) && t is { IsInterface: false, IsAbstract: false })
            .OrderBy(t => t.Name).ToList();

    [Fact]
    public void The_response_types_are_the_ones_this_test_knows_about()
    {
        // A new response type must be added here on purpose, together with its sentinel case in HiddenDataContractTests.
        Assert.Equal(
            ["AssessmentPackage", "AttemptResponse", "DraftSavedResponse", "HostRefusal", "MyAssessmentsResponse", "PingResponse", "ResultsResponse", "SignInResponse", "SubmissionReceipt"],
            AllResponseTypes().Select(t => t.Name));
    }

    [Theory]
    [MemberData(nameof(ResponseTypes))]
    public void A_response_holds_only_plain_values_and_contract_records(Type response)
    {
        var problems = new List<string>();
        Walk(response, response.Name, problems, []);
        Assert.True(problems.Count == 0, "Not allowed in a student-facing response (D-049):\n" + string.Join("\n", problems));
    }

    [Fact]
    public void Every_host_client_call_answers_with_a_checked_response_type()
    {
        var known = AllResponseTypes().ToHashSet();
        var methods = typeof(IHostClient).GetMethods();
        Assert.NotEmpty(methods);
        foreach (var m in methods)
        {
            Assert.True(m.ReturnType.IsGenericType && m.ReturnType.GetGenericTypeDefinition() == typeof(Task<>), $"{m.Name} must return Task<HostCallResult<…>>");
            var result = m.ReturnType.GetGenericArguments()[0];
            Assert.True(result.IsGenericType && result.GetGenericTypeDefinition() == typeof(HostCallResult<>), $"{m.Name} must return HostCallResult<…>");
            Assert.Contains(result.GetGenericArguments()[0], known);
        }
    }

    // The walk itself is checked too: a rule that lets everything through would pass every test above.
    private sealed record LeakyByEntity(AdAstra.Domain.AssessmentTestCase Test) : IHostResponse;
    private sealed record LeakyByTeacherView(IReadOnlyList<TestCaseView> Tests) : IHostResponse;
    private sealed record LeakyByObject(object Anything) : IHostResponse;
    private sealed record LeakyByName(string ReferenceSolution) : IHostResponse;
    private sealed record LeakyNested(IReadOnlyList<LeakyInner> Inner) : IHostResponse;
    private sealed record LeakyInner(string HiddenInput);
    private sealed record LeakyByDictionary(IReadOnlyDictionary<string, string> Bag) : IHostResponse;

    [Theory]
    [InlineData(typeof(LeakyByEntity), "AssessmentTestCase")]
    [InlineData(typeof(LeakyByTeacherView), "TestCaseView")]
    [InlineData(typeof(LeakyByObject), "Object")]
    [InlineData(typeof(LeakyByName), "ReferenceSolution")]
    [InlineData(typeof(LeakyNested), "HiddenInput")]
    [InlineData(typeof(LeakyByDictionary), "Dictionary")]
    public void The_walk_catches_a_leaky_response(Type leaky, string named)
    {
        var problems = new List<string>();
        Walk(leaky, leaky.Name, problems, []);
        Assert.Contains(problems, p => p.Contains(named, StringComparison.Ordinal));
    }

    [Fact]
    public void A_hidden_test_count_is_allowed_but_nothing_else_named_hidden()
    {
        Assert.DoesNotMatch(ForbiddenName, "HiddenCount");
        Assert.DoesNotMatch(ForbiddenName, "HiddenTotal");
        Assert.DoesNotMatch(ForbiddenName, "HiddenPassed");
        Assert.Matches(ForbiddenName, "HiddenInput");
        Assert.Matches(ForbiddenName, "HiddenTests");
        Assert.Matches(ForbiddenName, "IsHidden");
    }

    private static void Walk(Type type, string path, List<string> problems, HashSet<Type> seen)
    {
        var underlying = Nullable.GetUnderlyingType(type) ?? type;
        if (Plain.Contains(underlying) || underlying.IsEnum) return;

        if (underlying.IsGenericType && underlying.GetGenericTypeDefinition() == typeof(IReadOnlyList<>))
        {
            Walk(underlying.GetGenericArguments()[0], path + "[]", problems, seen);
            return;
        }

        var isContractRecord = underlying.IsSealed && underlying.Namespace == typeof(IHostResponse).Namespace
            || underlying.DeclaringType == typeof(HostContractShapeTests);   // the leaky samples above are walked like contracts
        if (!isContractRecord && !StudentFilterOutput.Contains(underlying))
        {
            problems.Add($"{path}: {underlying.FullName} (only plain values, enums, IReadOnlyList and contract records)");
            return;
        }
        if (!seen.Add(underlying)) return;

        if (underlying.GetFields(BindingFlags.Public | BindingFlags.Instance).Length > 0)
            problems.Add($"{path}: public fields are not allowed");
        foreach (var p in underlying.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (p.Name == "EqualityContract") continue;
            if (ForbiddenName.IsMatch(p.Name))
                problems.Add($"{path}.{p.Name}: the name says hidden test or solution");
            Walk(p.PropertyType, $"{path}.{p.Name}", problems, seen);
        }
    }
}
