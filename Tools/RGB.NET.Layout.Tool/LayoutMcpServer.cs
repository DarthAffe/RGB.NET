using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using RGB.NET.Layout.Authoring;

namespace RGB.NET.Layout.Tool;

/// <summary>
/// Runs the tool as an MCP server, so AI agents can use its commands as tools.
/// </summary>
/// <remarks>
/// The tools are defined in <see cref="LayoutMcpTools"/>, the topics of the guide and the schema are resources as well.
/// </remarks>
internal static class LayoutMcpServer
{
    #region Constants

    internal const string NAME = "rgbnet-layout";
    internal const string GUIDE_URI = "rgbnet-layout://guide/";
    internal const string SCHEMA_URI = "rgbnet-layout://schema";

    private const string INSTRUCTIONS = """
                                        Creates, checks, converts, inspects and renders RGB.NET device layouts, the JSON files with the position, size and shape of the LEDs of a device.
                                        Read the guide before writing or changing a layout, with the tool guide or the guide resources: first the workflow, then the format and the reference for the kind of device.
                                        Check a layout after every change and look at it with render, the image shows mistakes the numbers don't.
                                        """;

    #endregion

    #region Methods

    /// <summary>
    /// Runs the server on stdin and stdout until the client closes the connection.
    /// </summary>
    /// <param name="cancellationToken">The token to stop the server.</param>
    public static async Task RunAsync(CancellationToken cancellationToken)
    {
        await using StdioServerTransport transport = new(NAME);
        await RunAsync(transport, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Runs the server on the specified transport until the client closes the connection.
    /// </summary>
    /// <param name="transport">The transport to the client.</param>
    /// <param name="cancellationToken">The token to stop the server.</param>
    public static async Task RunAsync(ITransport transport, CancellationToken cancellationToken)
    {
        await using McpServer server = McpServer.Create(transport, CreateOptions());
        await server.RunAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Creates the options of the server with its tools and resources.
    /// </summary>
    /// <returns>The options.</returns>
    internal static McpServerOptions CreateOptions()
    {
        McpServerPrimitiveCollection<McpServerTool> tools = new();
        foreach (MethodInfo method in typeof(LayoutMcpTools).GetMethods(BindingFlags.Public | BindingFlags.Static).Where(x => x.IsDefined(typeof(McpServerToolAttribute))))
            tools.Add(McpServerTool.Create(method));

        McpServerResourceCollection resources = new();
        foreach (string topic in LayoutGuide.Topics)
        {
            LayoutGuide.TryGetTopic(topic, out string? text);
            resources.Add(McpServerResource.Create(() => text, new McpServerResourceCreateOptions
            {
                UriTemplate = GUIDE_URI + topic,
                Name = $"guide-{topic}",
                Title = $"Layout guide: {topic}",
                Description = GetDescription(topic),
                MimeType = "text/markdown"
            }));
        }

        resources.Add(McpServerResource.Create(() => LayoutSchema.Text, new McpServerResourceCreateOptions
        {
            UriTemplate = SCHEMA_URI,
            Name = "schema",
            Title = "Layout schema",
            Description = "The JSON schema of the layout format.",
            MimeType = "application/schema+json"
        }));

        return new McpServerOptions
        {
            ServerInfo = new Implementation { Name = NAME, Title = "RGB.NET layouts", Version = GetVersion() },
            ServerInstructions = INSTRUCTIONS,
            ToolCollection = tools,
            ResourceCollection = resources
        };
    }

    private static string GetDescription(string topic) => topic switch
    {
        "skill" => "The workflow for creating a layout with the tools and the rules of the format, read it first.",
        "format" => "The layout format with all properties.",
        "keyboards" => "Key sizes and rows of ANSI, ISO, JIS, ABNT and KS keyboards, the KLE import and its legends.",
        "devices" => "Mice, LED strips, fans, matrices and other devices, measuring from photos.",
        _ => $"The {topic} topic of the guide."
    };

    // Without the commit the build adds
    private static string GetVersion()
    {
        string? version = typeof(LayoutMcpServer).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        return version?.Split('+')[0] ?? "0.0.0";
    }

    #endregion
}
