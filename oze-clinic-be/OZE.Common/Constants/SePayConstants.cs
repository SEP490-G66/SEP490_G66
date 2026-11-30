namespace OZE.Common.Constants
{
    // SePay (https://sepay.vn): VietQR for bank transfers and a webhook for every money movement on the clinic account
    public static class SePayConstants
    {
        public const string Provider = "SEPAY";

        // appsettings "SePay" section
        public const string BankCodeKey = "SePay:BankCode";
        public const string AccountNumberKey = "SePay:AccountNumber";
        public const string AccountNameKey = "SePay:AccountName";
        public const string WebhookApiKeyKey = "SePay:WebhookApiKey";

        // SePay calls the webhook with "Authorization: Apikey <key>"
        public const string AuthorizationScheme = "Apikey";

        public const string QrImageUrl = "https://qr.sepay.vn/img";

        // Money coming in; "out" is money leaving the account
        public const string TransferIn = "in";

        public static class Status
        {
            public const string Matched = "MATCHED";
            public const string AmountMismatch = "AMOUNT_MISMATCH";
            public const string ReceiptNotPending = "RECEIPT_NOT_PENDING";
            public const string Unmatched = "UNMATCHED";
            public const string Ignored = "IGNORED";
        }
    }
}
