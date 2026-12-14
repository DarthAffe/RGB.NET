using System;
using System.CommandLine;
using System.IO;
using System.Text;
using RGB.NET.Layout.Tool;

// Redirected output is read by programs and AI agents, so it is UTF-8 and legends like "↑" or "¥" survive. The console keeps its own encoding.
InvocationConfiguration configuration = new();
if (Console.IsOutputRedirected) configuration.Output = CreateWriter(Console.OpenStandardOutput());
if (Console.IsErrorRedirected) configuration.Error = CreateWriter(Console.OpenStandardError());

// Async for the MCP server, it runs until the client closes stdin
return await LayoutCommands.Create().Parse(args).InvokeAsync(configuration).ConfigureAwait(false);

static StreamWriter CreateWriter(Stream stream) => new(stream, new UTF8Encoding(false)) { AutoFlush = true };
