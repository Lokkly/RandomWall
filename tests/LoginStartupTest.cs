using System;
using System.Reflection;

namespace RandomWall
{
    internal static class LoginStartupTest
    {
        private static void Check(string command, bool expected)
        {
            if (LoginStartup.IsOurCommand(command) != expected)
                throw new Exception("Unexpected command classification: " + command);
        }

        public static void Run()
        {
            Check("\"" + Assembly.GetExecutingAssembly().Location + "\" --login", true);
            Check(@"""C:\Мои программы\RandomWall.exe"" --login", true);
            Check(@"""\\server\share\RANDOMWALL.exe"" --login", true);
            Check(null, false);
            Check("", false);
            Check(@"""C:\Other.exe"" --login", false);
            Check(@"""C:\Other.exe"" ""C:\RandomWall.exe"" --login", false);
            Check(@"""C:\RandomWall.exe"" --other", false);
            Check(@"""C:\RandomWall.exe"" --login --other", false);
            Check(@"""C:\RandomWall.exe""", false);
            Check(@"""tmp\RandomWall.exe"" --login", false);
            Console.WriteLine("LoginStartupTest passed.");
        }
    }
}
