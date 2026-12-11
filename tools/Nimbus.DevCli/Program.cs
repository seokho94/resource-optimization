using Nimbus.DevCli;

// 사용법은 docs/testing/elevation-manual-check.md 6장.
Console.OutputEncoding = System.Text.Encoding.UTF8;
if (SafetyCommands.Handles(args))
    return SafetyCommands.Run(args);
return await StartupCommands.RunAsync(args);
