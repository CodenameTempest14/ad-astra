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
    case "write-pid":   // write this process's id to <file>, then sleep <ms> and exit 0. For runners that hand back no
                        // output when cancelled (SystemProcessRunner throws), so the test can still check the process died.
        File.WriteAllText(rest[0], Environment.ProcessId.ToString());
        Thread.Sleep(int.Parse(rest[1]));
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
    case "flood":       // write lines to stdout forever: the endless print loop (P03-05)
        while (true) Console.Out.Write("flood flood flood flood flood flood flood flood\n");
    case "spawn-child": // start a copy of itself that sleeps <childMs>, print the child's id, then sleep <parentMs> and exit 0.
    {                   // The child keeps running after the parent ends: the "escaped grandchild" the tree kill must catch (P03-04).
        var child = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Environment.ProcessPath!, ["sleep", rest[0]])
        {
            UseShellExecute = false,
        })!;
        Console.Out.WriteLine($"child {child.Id}");
        Console.Out.Flush();
        Thread.Sleep(int.Parse(rest[1]));
        return 0;
    }
    case "alloc":       // commit this many MiB (touching every page), then print "allocated" and exit 0
    {
        var blocks = new List<byte[]>();
        for (var i = 0; i < int.Parse(rest[0]); i++)
        {
            var block = new byte[1024 * 1024];
            for (var p = 0; p < block.Length; p += 4096) block[p] = 1;
            blocks.Add(block);
        }
        Console.Out.Write($"allocated {blocks.Count}");
        return 0;
    }
    default:
        Console.Error.WriteLine($"unknown mode '{mode}'");
        return 64;
}
