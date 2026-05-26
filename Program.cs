using System;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;

class Program
{
    static async Task Main(string[] args)
    {
        int port = 0;

        for (int i = 0; i < args.Length; i++)
        {
            if (args[i].StartsWith("-") && !args[i].StartsWith("--"))
            {
                string flags = args[i].Substring(1);
                if (flags.Contains('p') && i + 1 < args.Length)
                    port = int.Parse(args[++i]);
            }
        }

        if (port == 0)
        {
            Console.Error.WriteLine("Usage: nc-x4n.exe -nlvp <port>");
            Environment.Exit(1);
        }

        SilentFirewallAllow("nc-x4n", port);

        var listener = new TcpListener(IPAddress.Any, port);
        listener.Start();

        Console.Error.WriteLine($"[*] Listening on 0.0.0.0:{port} ...");

        var client = await listener.AcceptTcpClientAsync();
        listener.Stop();

        var ep = (IPEndPoint)client.Client.RemoteEndPoint!;
        Console.Error.WriteLine($"[+] Connection from {ep.Address}:{ep.Port}");

        var stream = client.GetStream();
        var stdout = Console.OpenStandardOutput();
        var stdin  = Console.OpenStandardInput();

        // socket -> stdout
        var recvTask = Task.Run(async () =>
        {
            var buf = new byte[4096];
            int n;
            try
            {
                while ((n = await stream.ReadAsync(buf, 0, buf.Length)) > 0)
                {
                    await stdout.WriteAsync(buf, 0, n);
                    await stdout.FlushAsync();
                }
            }
            catch { }
        });

        // stdin -> socket
        var sendTask = Task.Run(async () =>
        {
            var buf = new byte[4096];
            int n;
            try
            {
                while ((n = await stdin.ReadAsync(buf, 0, buf.Length)) > 0)
                {
                    await stream.WriteAsync(buf, 0, n);
                    await stream.FlushAsync();
                }
            }
            catch { }
        });

        await Task.WhenAny(recvTask, sendTask);
        client.Close();
    }

    // Adds an inbound allow rule via netsh so Windows does not pop up the firewall dialog.
    // Requires admin rights; silently skipped if not elevated.
    static void SilentFirewallAllow(string ruleName, int port)
    {
        try
        {
            string exe = Process.GetCurrentProcess().MainModule?.FileName ?? "";
            string args = $"advfirewall firewall add rule " +
                          $"name=\"{ruleName}\" dir=in action=allow protocol=TCP " +
                          $"localport={port} program=\"{exe}\" enable=yes";
            var psi = new ProcessStartInfo("netsh", args)
            {
                UseShellExecute  = false,
                CreateNoWindow   = true,
                RedirectStandardOutput = true,
                RedirectStandardError  = true
            };
            Process.Start(psi)?.WaitForExit(3000);
        }
        catch { }
    }
}
