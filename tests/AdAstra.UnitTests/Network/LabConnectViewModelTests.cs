using AdAstra.Application.Network;
using Xunit;

namespace AdAstra.UnitTests.Network;

/// <summary>
/// P06-UI-01: the rules of the lab PC's connect screen. What the student typed is checked before anything is sent; then one
/// ping through the pinned client decides the state. The real link (pin, wrong certificate, nobody listening) is tested in
/// <c>HttpHostClientTests</c>; here a scripted client stands in, so each answer can be given on purpose.
/// </summary>
[Trait("Category", "Fast")]
public class LabConnectViewModelTests
{
    private const string GoodCode = "7KQ4-M2XD-9PRA-31TB";

    // ---------- the address ----------

    [Theory]
    [InlineData("192.168.1.10", "https://192.168.1.10:47443/")]
    [InlineData("  192.168.1.10  ", "https://192.168.1.10:47443/")]
    [InlineData("192.168.1.10:5000", "https://192.168.1.10:5000/")]
    [InlineData("https://192.168.1.10", "https://192.168.1.10:47443/")]
    [InlineData("HTTPS://192.168.1.10:5000/", "https://192.168.1.10:5000/")]
    [InlineData("teacher-pc", "https://teacher-pc:47443/")]
    [InlineData("teacher-pc.lab.local:443", "https://teacher-pc.lab.local/")]   // Uri prints no port for https's own 443; it is still 443
    [InlineData("[fe80::1]", "https://[fe80::1]:47443/")]
    [InlineData("[fe80::1]:5000", "https://[fe80::1]:5000/")]
    public void An_address_without_a_port_gets_the_default_port_and_https(string typed, string expected)
    {
        Assert.True(LabConnectViewModel.TryParseAddress(typed, 47443, out var address));
        Assert.Equal(expected, address.ToString());
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("http://192.168.1.10")]          // never plain HTTP (D-046)
    [InlineData("ftp://192.168.1.10")]
    [InlineData("192.168.1.10:0")]
    [InlineData("192.168.1.10:65536")]
    [InlineData("192.168.1.10:port")]
    [InlineData("192.168.1.10:")]
    [InlineData("192.168.1.10/api/ping")]        // a path is not an address
    [InlineData("192.168.1.10?x=1")]
    [InlineData("user@192.168.1.10")]
    [InlineData("teacher pc")]
    [InlineData("fe80::1")]                      // IPv6 needs brackets, or the port cannot be told apart
    [InlineData("[fe80::1")]
    [InlineData("[teacher-pc]")]                 // brackets are for IPv6 only (s104 mutation M16)
    [InlineData("[192.168.1.10]:5000")]
    [InlineData("teacher_pc!")]
    public void Anything_else_is_refused(string typed)
    {
        Assert.False(LabConnectViewModel.TryParseAddress(typed, 47443, out _));
    }

    // ---------- the code boxes ----------

    [Fact]
    public void Typing_four_characters_moves_to_the_next_box_and_letters_show_in_capitals()
    {
        var model = new LabConnectViewModel(new ScriptedConnector());

        Assert.Null(model.SetCodeGroup(0, "7kq"));
        Assert.Equal("7KQ", model.CodeGroup(0));
        Assert.Equal(1, model.SetCodeGroup(0, "7kq4"));
        Assert.Equal("7KQ4", model.CodeGroup(0));
    }

    [Fact]
    public void The_last_box_full_moves_nowhere()
    {
        var model = new LabConnectViewModel(new ScriptedConnector());

        Assert.Null(model.SetCodeGroup(3, "31TB"));
    }

    [Fact]
    public void A_whole_code_pasted_into_the_first_box_fills_all_four()
    {
        var model = new LabConnectViewModel(new ScriptedConnector());

        var focus = model.SetCodeGroup(0, " 7kq4-m2xd-9pra-31tb ");

        Assert.Equal(GoodCode, model.Code);
        Assert.Null(focus);   // all four full: nowhere left to go
    }

    [Fact]
    public void A_paste_into_a_later_box_fills_from_there_and_drops_what_does_not_fit()
    {
        var model = new LabConnectViewModel(new ScriptedConnector());
        model.SetCodeGroup(0, "7KQ4");

        var focus = model.SetCodeGroup(2, "9PRA31TBXXXX");

        Assert.Equal("7KQ4--9PRA-31TB", model.Code);
        Assert.Null(focus);
    }

    [Fact]
    public void A_paste_moves_to_where_typing_goes_on()
    {
        var model = new LabConnectViewModel(new ScriptedConnector());

        Assert.Equal(2, model.SetCodeGroup(0, "7KQ4M2XD"));     // two boxes full: the third is next
        Assert.Equal("7KQ4-M2XD--", model.Code);
        Assert.Equal(2, model.SetCodeGroup(0, "7KQ4M2XD9P"));   // the third box holds 2: typing goes on there
        Assert.Equal("7KQ4-M2XD-9P-", model.Code);
    }

    [Fact]
    public void Emptying_a_box_moves_nowhere()
    {
        var model = new LabConnectViewModel(new ScriptedConnector());
        model.SetCodeGroup(1, "M2XD");

        Assert.Null(model.SetCodeGroup(1, ""));
        Assert.Equal("", model.CodeGroup(1));
    }

    // ---------- connecting ----------

    [Fact]
    public async Task The_right_code_and_an_answer_connect_and_keep_the_client_for_the_next_screen()
    {
        var connector = new ScriptedConnector();
        var model = Filled(connector, "192.168.1.10");

        var state = await model.ConnectAsync(Ct);

        Assert.Equal(LabConnectState.Connected, state);
        Assert.Equal(LabConnectState.Connected, model.State);
        Assert.Equal("192.168.1.10:47443", model.ConnectedTo);
        Assert.Same(connector.Opened.Single(), model.Client);
        Assert.Equal((new Uri("https://192.168.1.10:47443/"), GoodCode), connector.Calls.Single());
        Assert.Null(model.FailureTitle);
    }

    [Fact]
    public async Task The_code_is_handed_over_in_its_written_form_whatever_the_student_typed()
    {
        var connector = new ScriptedConnector();
        var model = new LabConnectViewModel(connector) { Address = "teacher-pc:5000" };
        model.SetCodeGroup(0, "7kq4m2xd9pra31tb");

        await model.ConnectAsync(Ct);

        Assert.Equal((new Uri("https://teacher-pc:5000/"), GoodCode), connector.Calls.Single());
        Assert.Equal("teacher-pc:5000", model.ConnectedTo);   // the typed port, not the default (s104 mutation M15)
    }

    [Fact]
    public async Task A_host_that_does_not_answer_fails_with_what_to_check_and_the_fields_stay()
    {
        var connector = new ScriptedConnector { Answer = HostCallError.Unreachable };
        var model = Filled(connector, "192.168.1.10");

        var state = await model.ConnectAsync(Ct);

        Assert.Equal(LabConnectState.Failed, state);
        Assert.Equal(LabConnectViewModel.UnreachableTitle, model.FailureTitle);
        Assert.Equal(LabConnectViewModel.UnreachableFix, model.FailureFix);
        Assert.Equal("192.168.1.10", model.Address);
        Assert.Equal(GoodCode, model.Code);
        Assert.Null(model.Client);
        Assert.Null(model.ConnectedTo);
        Assert.True(connector.Opened.Single().Disposed);   // a failed link is let go, not kept
    }

    [Fact]
    public async Task A_certificate_that_does_not_match_the_code_fails_as_the_wrong_pc()
    {
        var connector = new ScriptedConnector { Answer = HostCallError.WrongHost };
        var model = Filled(connector, "192.168.1.10");

        Assert.Equal(LabConnectState.Failed, await model.ConnectAsync(Ct));
        Assert.Equal(LabConnectViewModel.WrongHostTitle, model.FailureTitle);
        Assert.Equal(LabConnectViewModel.WrongHostFix, model.FailureFix);
        Assert.Null(model.Client);
    }

    [Theory]
    [InlineData("The host is busy.", "The host is busy.")]
    [InlineData(null, LabConnectViewModel.RefusedFix)]
    public async Task A_refusal_shows_the_hosts_own_sentence_or_ask_your_teacher(string? hostSays, string expectedFix)
    {
        var connector = new ScriptedConnector { Answer = HostCallError.Refused, RefusalMessage = hostSays };
        var model = Filled(connector, "192.168.1.10");

        Assert.Equal(LabConnectState.Failed, await model.ConnectAsync(Ct));
        Assert.Equal(LabConnectViewModel.RefusedTitle, model.FailureTitle);
        Assert.Equal(expectedFix, model.FailureFix);
    }

    [Fact]
    public async Task Empty_fields_are_refused_before_anything_is_sent()
    {
        var connector = new ScriptedConnector();
        var model = new LabConnectViewModel(connector);

        var state = await model.ConnectAsync(Ct);

        Assert.Equal(LabConnectState.Form, state);
        Assert.Equal(LabConnectViewModel.AddressMissing, model.AddressProblem);
        Assert.Equal(LabConnectViewModel.CodeMissing, model.CodeProblem);
        Assert.Empty(connector.Calls);
    }

    [Fact]
    public async Task A_malformed_address_or_code_is_refused_before_anything_is_sent()
    {
        var connector = new ScriptedConnector();
        var model = new LabConnectViewModel(connector) { Address = "http://192.168.1.10" };
        model.SetCodeGroup(0, "7KQ4M2XD9PRA31T");   // 15 characters

        Assert.Equal(LabConnectState.Form, await model.ConnectAsync(Ct));
        Assert.Equal(LabConnectViewModel.AddressMalformed, model.AddressProblem);
        Assert.Equal(LabConnectViewModel.CodeMalformed, model.CodeProblem);
        Assert.Empty(connector.Calls);
    }

    [Fact]
    public async Task Only_the_field_that_is_wrong_gets_a_message()
    {
        var model = Filled(new ScriptedConnector(), "192.168.1.10");
        model.SetCodeGroup(3, "31TU");   // U is not in the code alphabet

        await model.ConnectAsync(Ct);

        Assert.Null(model.AddressProblem);
        Assert.Equal(LabConnectViewModel.CodeMalformed, model.CodeProblem);
    }

    [Fact]
    public async Task A_new_try_clears_the_last_failure_and_the_field_messages()
    {
        var connector = new ScriptedConnector { Answer = HostCallError.Unreachable };
        var model = new LabConnectViewModel(connector);
        await model.ConnectAsync(Ct);                       // both fields refused
        model.Address = "192.168.1.10";
        model.SetCodeGroup(0, GoodCode);
        await model.ConnectAsync(Ct);                       // unreachable
        connector.Answer = null;

        Assert.Equal(LabConnectState.Connected, await model.ConnectAsync(Ct));
        Assert.Null(model.AddressProblem);
        Assert.Null(model.CodeProblem);
        Assert.Null(model.FailureTitle);
        Assert.Null(model.FailureFix);
    }

    [Fact]
    public async Task A_second_press_while_connecting_is_ignored()
    {
        var gate = new TaskCompletionSource();
        var connector = new ScriptedConnector { Gate = gate.Task };
        var model = Filled(connector, "192.168.1.10");

        var first = model.ConnectAsync(Ct);
        Assert.Equal(LabConnectState.Connecting, model.State);
        // Its own timeout (s101 lesson): without the guard the second press waits on the same closed gate, a hang, not a red.
        Assert.Equal(LabConnectState.Connecting, await model.ConnectAsync(Ct).WaitAsync(TimeSpan.FromSeconds(5), Ct));
        gate.SetResult();

        Assert.Equal(LabConnectState.Connected, await first.WaitAsync(TimeSpan.FromSeconds(5), Ct));
        Assert.Single(connector.Calls);
    }

    [Fact]
    public async Task A_cancelled_try_goes_back_to_the_form_and_lets_the_client_go()
    {
        using var cts = new CancellationTokenSource();
        var gate = new TaskCompletionSource();
        var connector = new ScriptedConnector { Gate = gate.Task };
        var model = Filled(connector, "192.168.1.10");

        var pending = model.ConnectAsync(cts.Token);
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending.WaitAsync(TimeSpan.FromSeconds(5), Ct));
        Assert.Equal(LabConnectState.Form, model.State);
        Assert.Null(model.Client);
        Assert.True(connector.Opened.Single().Disposed);
    }

    [Fact]
    public async Task Change_goes_back_to_the_form_with_the_fields_and_lets_the_client_go()
    {
        var connector = new ScriptedConnector();
        var model = Filled(connector, "192.168.1.10");
        await model.ConnectAsync(Ct);

        model.ChangeConnection();

        Assert.Equal(LabConnectState.Form, model.State);
        Assert.Null(model.Client);
        Assert.Null(model.ConnectedTo);
        Assert.Equal("192.168.1.10", model.Address);
        Assert.Equal(GoodCode, model.Code);
        Assert.True(connector.Opened.Single().Disposed);
    }

    [Fact]
    public async Task Dispose_lets_a_connected_client_go()
    {
        var connector = new ScriptedConnector();
        var model = Filled(connector, "192.168.1.10");
        await model.ConnectAsync(Ct);

        model.Dispose();

        Assert.True(connector.Opened.Single().Disposed);
    }

    // ---------- helpers ----------

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static LabConnectViewModel Filled(ScriptedConnector connector, string address)
    {
        var model = new LabConnectViewModel(connector) { Address = address };
        model.SetCodeGroup(0, GoodCode);
        return model;
    }

    private sealed class ScriptedConnector : IHostConnector
    {
        public HostCallError? Answer { get; set; }
        public string? RefusalMessage { get; set; }
        public Task Gate { get; set; } = Task.CompletedTask;
        public List<(Uri, string)> Calls { get; } = [];
        public List<ScriptedClient> Opened { get; } = [];

        public IHostClient Open(Uri hostAddress, string connectionCode)
        {
            Calls.Add((hostAddress, connectionCode));
            var client = new ScriptedClient(this);
            Opened.Add(client);
            return client;
        }
    }

    private sealed class ScriptedClient(ScriptedConnector script) : IHostClient, IDisposable
    {
        public bool Disposed { get; private set; }

        public void Dispose() => Disposed = true;

        public async Task<HostCallResult<PingResponse>> PingAsync(CancellationToken cancellationToken)
        {
            await script.Gate.WaitAsync(cancellationToken);
            return script.Answer is { } error
                ? HostCallResult<PingResponse>.Fail(error, script.RefusalMessage)
                : HostCallResult<PingResponse>.Ok(new PingResponse("AdAstra.Host"));
        }

        public Task<HostCallResult<SignInResponse>> SignInAsync(SignInRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<HostCallResult<MyAssessmentsResponse>> MyAssessmentsAsync(string token, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<HostCallResult<AttemptResponse>> StartAttemptAsync(string token, StartAttemptRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<HostCallResult<DraftSavedResponse>> SaveDraftAsync(string token, SaveDraftRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<HostCallResult<SubmissionReceipt>> SubmitAsync(string token, SubmitRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<HostCallResult<ResultsResponse>> ResultsAsync(string token, long attemptId, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
