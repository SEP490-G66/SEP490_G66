namespace OZE.Common.Models
{
    // Body SePay posts to the webhook for every transaction on the linked account (https://docs.sepay.vn)
    public class SePayWebhookRequest
    {
        public long Id { get; set; }
        public string? Gateway { get; set; }
        public string? TransactionDate { get; set; }
        public string? AccountNumber { get; set; }
        // Payment code SePay found in the content (by the pattern set on the SePay dashboard), may be null
        public string? Code { get; set; }
        public string? Content { get; set; }
        // "in" or "out"
        public string? TransferType { get; set; }
        public decimal TransferAmount { get; set; }
        public decimal Accumulated { get; set; }
        public string? SubAccount { get; set; }
        public string? ReferenceCode { get; set; }
        public string? Description { get; set; }
    }

    // The clinic account the patient transfers to; the page draws the VietQR from it
    public class CashierTransferAccountResponse
    {
        public bool Enabled { get; set; }
        public string? BankCode { get; set; }
        public string? AccountNumber { get; set; }
        public string? AccountName { get; set; }
        public string QrImageUrl { get; set; } = string.Empty;
    }

    // What a bank transfer did to the receipt named in its content
    public class TransferMatchResult
    {
        public string Status { get; set; } = string.Empty;
        public string? ReceiptCode { get; set; }
        public int? PatientId { get; set; }
        // The receptionist who made the receipt: told about the money, and the money counts in their cash session
        public string? ReceivedByUserId { get; set; }
        public decimal ReceiptAmount { get; set; }
    }
}
