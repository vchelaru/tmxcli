namespace TmxCli;

/// <summary>A refusal or bad input: the message goes to stderr as it is, and the exit code is 2.</summary>
class CliError(string message) : Exception(message);
