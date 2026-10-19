namespace DocView.Presentation.Core;

/// <summary>Drains accepted opening work; an already reported terminal failure must not poison later window close.</summary>
public static class ExternalFileOpenDrain
{
    /// <summary>Completion includes preparation cleanup; caller cancellation cannot stand in for unfinished cleanup.</summary>
    public static async Task WaitAsync(Task acceptedOpen, CancellationToken token)
    {
        try { await acceptedOpen.WaitAsync(token).ConfigureAwait(false); }
        catch (Exception) when (acceptedOpen.IsCompleted) { /* The opener reports its original outcome; shutdown still reviews retained owners. */ }
    }
}
