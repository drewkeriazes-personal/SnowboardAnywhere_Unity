using System;

namespace SnowboardAnywhere.ParkCheck
{
    static class Program
    {
        static int Main(string[] args) => Command.Run(args, Console.OpenStandardInput(), Console.Out, Console.Error);
    }
}
