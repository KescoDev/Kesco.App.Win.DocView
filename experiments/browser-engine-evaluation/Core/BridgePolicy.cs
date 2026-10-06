using System.Security.Cryptography;
using System.Text;
using DocView.Browser.Contracts;

namespace DocView.BrowserEvaluation;

/// <summary>Experiment-only serial bridge policy; it grants no desktop, database or document mutation authority.</summary>
/// <remarks>The UI owner supplies actual top-level source, never a JSON origin. Each navigation invalidates old
/// session/capability and pending replies; close permanently rejects messages. Bounded native payload parsing
/// delegates to the unchanged neutral production contract. Access only on the owning dispatcher.</remarks>
public sealed class BridgePolicy
{
    private readonly string origin;
    private readonly HashSet<Guid> pending = [];
    private string? address;
    private bool loaded, closed;
    /// <summary>Fresh bootstrap for the current fixture navigation. Never log its capability.</summary>
    public BrowserBootstrap? Bootstrap { get; private set; }
    /// <summary>Creates a bridge for exactly one numeric loopback HTTP origin.</summary>
    public BridgePolicy(Uri origin)
    {
        if (origin.Scheme != "http" || origin.Host != "127.0.0.1" || origin.UserInfo.Length != 0 ||
            origin.AbsolutePath != "/" || origin.Query.Length != 0 || origin.Fragment.Length != 0)
            throw new ArgumentException("Invalid fixture origin.");
        this.origin = BrowserOrigins.Origin(origin);
    }
    /// <summary>Only fixture-origin HTTP resources are admitted; data/file/javascript and other loopback services are denied.</summary>
    public bool Allows(string uri) => !closed && Uri.TryCreate(uri, UriKind.Absolute, out var parsed) &&
        parsed.Scheme == "http" && parsed.UserInfo.Length == 0 && BrowserOrigins.Origin(parsed) == origin;
    /// <summary>Invalidates the previous session before navigation; redirects start a new generation.</summary>
    public BrowserBootstrap Begin(string uri)
    {
        if (!Allows(uri)) throw new InvalidOperationException("OriginDenied");
        address = uri; loaded = false; pending.Clear();
        return Bootstrap = new(Guid.NewGuid(), origin + "/callback", Convert.ToHexString(RandomNumberGenerator.GetBytes(32)), origin);
    }
    /// <summary>Bootstrap becomes usable only after successful current top-level navigation.</summary>
    public bool Complete(string source)
    {
        loaded = !closed && address == source && Allows(source);
        return loaded;
    }
    /// <summary>Accepts one exact-origin/main-document proposal with bounded outstanding IDs; invalid input never throws outward.</summary>
    public EmbeddedSelectionProposal? Accept(string source, bool mainFrame, string json)
    {
        if (closed || !loaded || !mainFrame || source != address || Bootstrap is null ||
            json.Length > BrowserProtocol.MaxBytes || Encoding.UTF8.GetByteCount(json) > BrowserProtocol.MaxBytes) return null;
        try
        {
            var proposal = EmbeddedSelectionProposal.Parse(json, origin);
            if (proposal.SessionId != Bootstrap.SessionId ||
                !CryptographicOperations.FixedTimeEquals(Convert.FromHexString(proposal.Capability), Convert.FromHexString(Bootstrap.Capability)) ||
                pending.Count >= 16 || !pending.Add(proposal.MessageId)) return null;
            return proposal;
        }
        catch (Exception error) when (error is System.Text.Json.JsonException or InvalidDataException or FormatException or InvalidOperationException or OverflowException)
        { return null; }
    }
    /// <summary>Removes only a current pending reply; old navigation/closed-owner replies cannot be delivered.</summary>
    public bool Reply(Guid session, Guid message) => !closed && loaded && Bootstrap?.SessionId == session && pending.Remove(message);
    /// <summary>Permanent owner-close barrier independent of browser callbacks.</summary>
    public void Close() { closed = true; loaded = false; pending.Clear(); Bootstrap = null; }
}
