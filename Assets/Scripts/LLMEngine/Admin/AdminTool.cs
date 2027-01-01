using System.Threading.Tasks;

internal interface AdminTool
{
    string Name { get; }
    Task<AdminToolResult> Run(AdminToolCall call);
}
