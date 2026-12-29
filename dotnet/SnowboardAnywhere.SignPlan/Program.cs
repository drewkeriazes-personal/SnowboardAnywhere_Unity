using System;
using System.IO;
using System.Text;

namespace SnowboardAnywhere.SignPlan
{
    static class Program
    {
        static int Main(string[] args)
        {
            // not Console.Out: its code page would garble a run's accents
            var utf8 = new UTF8Encoding(false);
            using var output = new StreamWriter(Console.OpenStandardOutput(), utf8);
            using var error = new StreamWriter(Console.OpenStandardError(), utf8);
            return Command.Run(args, output, error);
        }
    }
}
