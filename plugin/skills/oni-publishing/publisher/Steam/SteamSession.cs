using Steamworks;

namespace OniPublish.Steam;

/// <summary>
/// This program signed into the Steam client running on this machine as Oxygen Not Included, until disposed. Steam
/// must be running and signed in; no password is asked.
/// </summary>
internal sealed class SteamSession : IDisposable
{
    public static readonly AppId_t OxygenNotIncluded = new(457140);

    private SteamSession()
    {
    }

    public static SteamSession Open(TextWriter output)
    {
        NativeSteamLibrary.UseTheGamesLibrary();
        // steam_appid.txt is read from the working folder; the environment variable works from anywhere.
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("SteamAppId")))
        {
            Environment.SetEnvironmentVariable("SteamAppId", OxygenNotIncluded.ToString());
        }
        if (!SteamAPI.Init())
        {
            throw new PublishException("Steam is not running or not signed in (SteamAPI.Init failed).");
        }
        SteamSession session = new();
        try
        {
            // Remote storage answers NotLoggedOn until the client has finished connecting this app.
            DateTime ready = DateTime.UtcNow.AddSeconds(15);
            while (!SteamUser.BLoggedOn() && DateTime.UtcNow < ready)
            {
                Pump(1, 100);
            }
            Pump(30, 100);
            output.WriteLine($"Steam user {SteamFriends.GetPersonaName()} ({SteamUser.GetSteamID()}), connected {SteamUser.BLoggedOn()}");
            return session;
        }
        catch
        {
            session.Dispose();
            throw;
        }
    }

    /// <summary>Lets Steam deliver its callbacks <paramref name="times"/> times, <paramref name="milliseconds"/> apart.</summary>
    public static void Pump(int times, int milliseconds)
    {
        for (int i = 0; i < times; i++)
        {
            SteamAPI.RunCallbacks();
            Thread.Sleep(milliseconds);
        }
    }

    /// <summary>Waits up to ten minutes for a Steam call's result.</summary>
    public static T Await<T>(SteamAPICall_t call, string what) where T : struct
    {
        if (call == SteamAPICall_t.Invalid)
        {
            throw new PublishException($"{what}: Steam refused the call.");
        }
        T result = default;
        bool done = false, failed = false;
        using CallResult<T> handler = CallResult<T>.Create((r, ioFailure) =>
        {
            result = r;
            failed = ioFailure;
            done = true;
        });
        handler.Set(call);
        DateTime limit = DateTime.UtcNow.AddMinutes(10);
        while (!done && DateTime.UtcNow < limit)
        {
            Pump(1, 50);
        }
        if (!done || failed)
        {
            throw new PublishException($"{what}: no answer from Steam.");
        }
        return result;
    }

    public void Dispose() => SteamAPI.Shutdown();
}
