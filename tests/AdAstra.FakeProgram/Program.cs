// A tiny program the runner tests start instead of a real compiler or student program (P03-03..06).
// It does exactly what its first argument says, so every test knows what the "student program" will do.
// Not part of the product; never shipped.
using System.Text;

var utf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
Console.InputEncoding = utf8;
Console.OutputEncoding = utf8;

var mode = args.Length > 0 ? args[0] : "";
var rest = args.Skip(1).ToArray();

switch (mode)
{
    case "args":        // print each remaining argument on its own line, between < and >
        foreach (var a in rest) Console.WriteLine($"<{a}>");
        return 0;
    case "echo-stdin":  // copy standard input to standard output
        Console.Out.Write(Console.In.ReadToEnd());
        return 0;
    case "stderr":      // write the text to standard error
        Console.Error.Write(rest[0]);
        return 0;
    case "exit":        // end with this exit code
        return int.Parse(rest[0]);
    case "sleep":       // wait this many milliseconds, then exit 0
        Thread.Sleep(int.Parse(rest[0]));
        return 0;
    case "cwd":         // print the working directory
        Console.Out.Write(Environment.CurrentDirectory);
        return 0;
    case "big-output":  // write this many bytes ('x') to stdout and to stderr, then exit 0
        var n = int.Parse(rest[0]);
        var chunk = new string('x', 4096);
        for (var written = 0; written < n; written += chunk.Length)
        {
            var part = chunk[..Math.Min(chunk.Length, n - written)];
            Console.Out.Write(part);
            Console.Error.Write(part);
        }
        return 0;
    default:
        Console.Error.WriteLine($"unknown mode '{mode}'");
        return 64;
}
