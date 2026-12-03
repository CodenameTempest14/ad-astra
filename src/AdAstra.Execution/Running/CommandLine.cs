using System.Text;

namespace AdAstra.Execution.Running;

/// <summary>
/// Builds the one command-line string Windows wants from a list of arguments, so the program's C runtime splits it back
/// into exactly the same list (the rules of CommandLineToArgvW / the Microsoft C runtime: backslashes are literal unless
/// they come before a double quote). .NET's ProcessStartInfo.ArgumentList does the same internally; we cannot use it
/// because we call CreateProcessW ourselves (to create the process inside its Job Object, P03-04).
/// No shell ever sees this string: CreateProcessW starts the program directly.
/// </summary>
internal static class CommandLine
{
    public static string Build(string program, IReadOnlyList<string> arguments)
    {
        // The program path is always quoted (a path cannot contain a double quote, so no escaping is needed).
        var sb = new StringBuilder().Append('"').Append(program).Append('"');
        foreach (var arg in arguments)
        {
            sb.Append(' ');
            Append(sb, arg);
        }
        return sb.ToString();
    }

    private static void Append(StringBuilder sb, string arg)
    {
        if (arg.Length > 0 && arg.IndexOfAny([' ', '\t', '\n', '\v', '"']) < 0)
        {
            sb.Append(arg);   // nothing that splits or quotes: pass as is (backslashes are literal here)
            return;
        }

        sb.Append('"');
        for (var i = 0; ; i++)
        {
            var backslashes = 0;
            while (i < arg.Length && arg[i] == '\\') { i++; backslashes++; }

            if (i == arg.Length)
            {
                sb.Append('\\', backslashes * 2);       // before the closing quote: double them so they stay literal
                break;
            }
            if (arg[i] == '"')
            {
                sb.Append('\\', backslashes * 2 + 1);   // double the backslashes, then escape the quote itself
                sb.Append('"');
            }
            else
            {
                sb.Append('\\', backslashes);           // not before a quote: literal, as they are
                sb.Append(arg[i]);
            }
        }
        sb.Append('"');
    }
}
