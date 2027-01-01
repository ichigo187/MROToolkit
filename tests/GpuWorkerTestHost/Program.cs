using System.Diagnostics;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;

if (args.Length == 1 && args[0] == "idle") { Thread.Sleep(Timeout.Infinite); return 0; }
if (args.Length != 4) return 2;
using var pipe = new NamedPipeClientStream(".", args[1], PipeDirection.InOut);
pipe.Connect(5000);
using var reader = new StreamReader(pipe, new UTF8Encoding(false));
using var writer = new StreamWriter(pipe, new UTF8Encoding(false)) { AutoFlush = true };
writer.WriteLine("MRT_GPU_1 " + args[2]);
string? line;
while ((line = reader.ReadLine()) != null)
{
    using var request = JsonDocument.Parse(line);
    string? operation = request.RootElement.GetProperty("Operation").GetString();
    if (operation == "hang") { Thread.Sleep(Timeout.Infinite); return 1; }
    if (operation == "crash") return 7;
    if (operation == "child")
    {
        var start = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false, CreateNoWindow = true };
        // The child connects to the same fixture only when asked; otherwise it remains idle.
        start.ArgumentList.Add("idle");
        using var child = Process.Start(start)!;
        writer.WriteLine(JsonSerializer.Serialize(new { Success = true, Session = args[2], Value = child.Id }));
        continue;
    }
    writer.WriteLine(JsonSerializer.Serialize(new
    {
        Success = true, Session = args[2], Value = Environment.ProcessId,
        Text = operation, Buffer = request.RootElement.TryGetProperty("Buffer", out var buffer) ? buffer : JsonSerializer.SerializeToElement<byte[]?>(null),
        OtherValue = request.RootElement.GetProperty("Value").GetInt32()
    }));
}
return 0;
