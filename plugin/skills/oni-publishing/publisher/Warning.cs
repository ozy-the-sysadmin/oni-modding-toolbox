namespace OniPublish;

/// <summary>Something the player should see that does not stop the command.</summary>
internal static class Warning
{
    public static void Write(string message) => Console.Error.WriteLine($"WARNING: {message}");
}
