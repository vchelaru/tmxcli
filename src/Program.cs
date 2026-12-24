using System.Text;
using TmxCli;

try
{
    var output = Cli.Run(args) + "\n";
    if (Console.IsOutputRedirected)
    {
        using var stdout = Console.OpenStandardOutput();
        stdout.Write(Encoding.UTF8.GetBytes(output));
    }
    else Console.Write(output);
    return 0;
}
catch (Exception e) when (e is CliError or IOException or UnauthorizedAccessException)
{
    Console.Error.Write(e.Message + "\n");
    return 2;
}
