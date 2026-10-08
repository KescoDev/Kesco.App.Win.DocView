namespace DocView.Application;

/// <summary>Original master.dbo.sp_SendFax source binding, supplied by the native fax source owner.</summary>
/// <remarks>The server-visible file identity and archive/image IDs come from the prepared source, never from an
/// arbitrary UI path. The owner retains source readiness/rights through dispatch and preserves it on Unknown.</remarks>
public interface IPreparedLegacyFax : IPreparedFax
{
    /// <summary>Original КодАрхиваИзображений parameter, not a guessed SQL server number.</summary>
    int ImageArchiveId { get; }
    /// <summary>Existing server-readable FileName contract; no client reopen or copy to an invented share.</summary>
    string ServerFileName { get; }
    /// <summary>Optional original Code argument; zero means omit the argument, as in FaxDALC.SendFax.</summary>
    int DocumentImageId { get; }
}
