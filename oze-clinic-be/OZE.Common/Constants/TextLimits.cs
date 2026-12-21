namespace OZE.Common.Constants
{
    // Length limit of free text whose column has no size of its own (nvarchar(max)): notes, descriptions
    public static class TextLimits
    {
        public const int LongText = 2000;
        public const string LongTextMessage = "Text cannot exceed 2000 characters.";
    }
}
