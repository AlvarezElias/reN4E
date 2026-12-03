using Microsoft.AspNetCore.Components;
using ReN4.Web.Services;

namespace ReN4.Web.Components;

/// <summary>Base for components that live inside the editor and need the open profile.</summary>
public abstract class EditorChild : ComponentBase
{
    [CascadingParameter] public EditorContext Ctx { get; set; } = null!;
}
