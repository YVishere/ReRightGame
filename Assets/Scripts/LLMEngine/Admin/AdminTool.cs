using System.Threading.Tasks;

internal interface AdminTool
{
    string Name { get; }
    Task<string> Run(AdminToolCall call);
}
