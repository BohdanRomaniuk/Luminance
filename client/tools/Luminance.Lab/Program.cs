using System.IO.Compression;
using Luminance.Device;
using Luminance.Device.Demo;
using Luminance.Lab;

// Trying out scans on a computer, without a tree or without a phone.
//
//   demo [LEDS] [VIEWS]
//       a complete scan of a simulated tree with a simulated controller
//
//   scan ADDRESS [VIEWS] [FOLDER]
//       The same with a real controller, or with its firmware in an emulator. Only the camera and the tree
//       are simulated: the program asks the controller for the colours its LEDs show and paints the
//       photo a phone would take of them. The controller keeps the map of the simulated tree afterwards.
//       With a FOLDER the photos are kept, for "replay".
//
//   replay FILE [MAP]
//       repeats the calculation from the photos of a scan, which the application can send with
//       "Share the photos of the last scan", and writes the map to a file

try
{
    switch (args)
    {
        case ["demo", .. var rest]:
            using (var controller = new DemoController(rest.Length > 0 ? int.Parse(rest[0]) : 300))
                return await TrialScan.RunAsync(controller, rest.Length > 1 ? int.Parse(rest[1]) : 4, folder: null) ? 0 : 1;

        case ["scan", var typed, .. var rest]:
            string address = HttpController.AddressFrom(typed) ?? throw new ArgumentException($"\"{typed}\" is no address.");
            using (var controller = new HttpController(address))
                return await TrialScan.RunAsync(controller, rest.Length > 0 ? int.Parse(rest[0]) : 4, rest.Length > 1 ? rest[1] : null) ? 0 : 1;

        case ["replay", var source, .. var rest]:
            if (Directory.Exists(source)) return Replay.Run(source, rest.FirstOrDefault()) ? 0 : 1;
            string unpacked = Directory.CreateTempSubdirectory("luminance").FullName;
            try
            {
                ZipFile.ExtractToDirectory(source, unpacked);
                return Replay.Run(unpacked, rest.FirstOrDefault()) ? 0 : 1;
            }
            finally
            {
                Directory.Delete(unpacked, recursive: true);
            }

        default:
            Console.Error.WriteLine("demo [LEDS] [VIEWS]  |  scan ADDRESS [VIEWS] [FOLDER]  |  replay FILE [MAP]");
            return 2;
    }
}
catch (Exception e) when (e is ControllerException or InvalidDataException or ArgumentException or FormatException or IOException)
{
    Console.Error.WriteLine(e.Message);
    return 1;
}
