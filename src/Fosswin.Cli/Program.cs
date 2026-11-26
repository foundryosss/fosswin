using System;
using System.Collections.Generic;
using System.Linq;
using Fosswin.Core;

namespace Fosswin.Cli
{
    /// <summary>
    /// fosswin CLI. Usage: fosswin [options] &lt;command&gt; [args]
    /// Commands: list | search &lt;q&gt; | info &lt;id&gt; | install &lt;ids...&gt; | uninstall &lt;ids...&gt;
    ///           | update [ids...] | installed | doctor
    /// Options: -y/--yes  --dry-run  --allow-unverified  --arch x64|arm64|x86|any
    ///          --catalog DIR (repeatable)  --quiet-progress
    /// </summary>
    public static class Program
    {
        public static int Main(string[] args)
        {
            var opts = new Options();
            var positional = new List<string>();
            string command = null;
            for (var i = 0; i < args.Length; i++)
            {
                var a = args[i];
                switch (a)
                {
                    case "--version": Console.WriteLine("fosswin 1.0.0 (C#)"); return 0;
                    case "-y": case "--yes": opts.Yes = true; break;
                    case "--dry-run": opts.DryRun = true; break;
                    case "--allow-unverified": opts.AllowUnverified = true; break;
                    case "--quiet-progress": opts.QuietProgress = true; break;
                    case "--arch": opts.Arch = args[++i]; break;
                    case "--catalog": opts.ExtraCatalogs.Add(args[++i]); break;
                    case "-h": case "--help": PrintHelp(); return 0;
                    default:
                        if (a.StartsWith("-")) { Console.Error.WriteLine($"unknown option {a}"); PrintHelp(); return 2; }
                        if (command == null) command = a; else positional.Add(a);
                        break;
                }
            }
            if (command == null) { PrintHelp(); return 2; }
            try
            {
                switch (command)
                {
                    case "list": return Commands.CmdList(opts);
                    case "search": return Commands.CmdSearch(positional.FirstOrDefault() ?? "", opts);
                    case "info": return Commands.CmdInfo(positional.FirstOrDefault() ?? "", opts);
                    case "install": return Commands.CmdInstallAsync(positional.ToArray(), opts).GetAwaiter().GetResult();
                    case "uninstall": return Commands.CmdUninstall(positional.ToArray(), opts);
                    case "update": return Commands.CmdUpdateAsync(positional.ToArray(), opts).GetAwaiter().GetResult();
                    case "installed": return Commands.CmdInstalled(opts);
                    case "doctor": return Commands.CmdDoctor(opts);
                    default:
                        Console.Error.WriteLine($"unknown command '{command}'");
                        PrintHelp();
                        return 2;
                }
            }
            catch (FosswinException ex)
            {
                Console.Error.WriteLine($"error: {ex.Message}");
                return 1;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"error: {ex.Message}");
                return 1;
            }
        }

        private static void PrintHelp()
        {
            Console.WriteLine(
@"fosswin - install open-source software from official GitHub releases on Windows.

Usage: fosswin [options] <command> [args]

Commands:
  list                      list all packages in the catalog
  search <query>            search (also matches paid apps being replaced)
  info <id>                 package details
  install <id...>           download, SHA-256 verify and install
  uninstall <id...>         uninstall
  update [id...]            update installed packages to latest GitHub releases
  installed                 list installed packages
  doctor                    environment and catalog health

Options:
  -y, --yes                 skip confirmation
  --dry-run                 show what would happen, change nothing
  --arch x64|arm64|x86|any  architecture (default x64)
  --catalog DIR             extra catalog directory (repeatable)
  --allow-unverified        allow assets without a published SHA-256 (not recommended)
  --quiet-progress          hide download progress");
        }
    }
}
