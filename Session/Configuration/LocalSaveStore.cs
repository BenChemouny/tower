using System;

namespace Tower.Session.Configuration;

// Hosts with a volatile filesystem can commit completed local files to durable storage.
internal static class LocalSaveStore
{
    public static Action<string> Persist { get; set; }
}
