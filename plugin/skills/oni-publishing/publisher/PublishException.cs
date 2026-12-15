namespace OniPublish;

/// <summary>A refusal or failure told to the player as one message, without a stack trace.</summary>
internal sealed class PublishException(string message) : Exception(message);
