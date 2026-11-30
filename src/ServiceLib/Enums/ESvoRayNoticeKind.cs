namespace ServiceLib.Enums;

/// <summary>The kind of a short notice the window shows; it picks the notice's icon and colour.</summary>
public enum ESvoRayNoticeKind
{
    /// <summary>Something was done: saved, copied, switched on or off.</summary>
    Success,

    /// <summary>Something is under way ("Applying routing…") or a neutral remark.</summary>
    Info,

    /// <summary>Nothing went wrong, but something was not done or needs a look.</summary>
    Warning,

    /// <summary>Something failed.</summary>
    Error,
}
