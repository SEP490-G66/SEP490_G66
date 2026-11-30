namespace OZE.Domain.Entities
{
    // A money movement the bank gateway (SePay) reported on the clinic account, kept once per gateway id
    public class BankTransaction
    {
        public long Id { get; set; }
        public string Provider { get; set; } = string.Empty;
        // The gateway's own id of the transaction; SePay may send the same one again
        public long ProviderTransactionId { get; set; }
        public string? Gateway { get; set; }
        public string? AccountNumber { get; set; }
        public string? TransactionDate { get; set; }
        public string TransferType { get; set; } = string.Empty;
        public decimal Amount { get; set; }
        public string? Content { get; set; }
        public string? ReferenceCode { get; set; }
        // The receipt (PT-yyMMdd-nnnnnn) found in the transfer content, if any
        public string? ReceiptCode { get; set; }
        // MATCHED | AMOUNT_MISMATCH | RECEIPT_NOT_PENDING | UNMATCHED | IGNORED
        public string Status { get; set; } = string.Empty;
        public DateTimeOffset CreatedAt { get; set; }
    }
}
