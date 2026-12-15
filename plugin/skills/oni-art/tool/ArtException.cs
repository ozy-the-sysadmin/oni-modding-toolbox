namespace OniArt;

/// <summary>A failure the user can act on: printed as one line, without a stack trace.</summary>
sealed class ArtException(string message) : Exception(message);
