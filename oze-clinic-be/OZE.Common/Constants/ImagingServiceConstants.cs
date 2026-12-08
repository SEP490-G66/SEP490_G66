namespace OZE.Common.Constants
{
    // Imaging services the doctor orders (Services in the X-ray room with a device modality)
    public static class ImagingServiceConstants
    {
        // Device modalities a service can be taken on
        public static readonly string[] Modalities =
        {
            ImagingCaptureConstants.ModalityPanoramic,
            ImagingCaptureConstants.ModalityPeriapical,
            ImagingCaptureConstants.ModalityCephalometric,
            ImagingCaptureConstants.ModalityCbct
        };

        // How the doctor gives the area to take on the order:
        // TEETH: picks teeth on the dental chart (ImagingAreaOptions: the jaws shown, UPPER and/or LOWER; empty = both)
        // SIDES: picks one or more of the choices in ImagingAreaOptions (e.g. left / right)
        // FIXED: nothing to pick, the area is ImagingDefaultArea
        public const string AreaTeeth = "TEETH";
        public const string AreaSides = "SIDES";
        public const string AreaFixed = "FIXED";
        public static readonly string[] AreaModes = { AreaTeeth, AreaSides, AreaFixed };

        public const string JawUpper = "UPPER";
        public const string JawLower = "LOWER";
        public static readonly string[] Jaws = { JawUpper, JawLower };

        // ImagingAreaOptions keeps its choices in one column, separated by this
        public const char OptionSeparator = ';';

        public const int ModalityMaxLength = 20;
        public const int AreaModeMaxLength = 20;
        public const int DefaultAreaMaxLength = 100;
        public const int AreaOptionsMaxLength = 300;

        public static List<string> SplitOptions(string? options) =>
            (options ?? string.Empty)
                .Split(OptionSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .ToList();
    }
}
