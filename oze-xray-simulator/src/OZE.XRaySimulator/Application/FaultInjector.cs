namespace OZE.XRaySimulator.Application;

/// <summary>
/// Cấu hình tiêm lỗi giả lập phục vụ kiểm thử khả năng chịu lỗi (lỗi chụp, độ trễ hoặc rớt webhook).
/// </summary>
public sealed record FaultConfig
{
    public string? NextCaptureFailureCode { get; set; }
    public string? NextCaptureFailureMessage { get; set; }
    public int WebhookDelayMilliseconds { get; set; } = 0;
    public bool DropWebhooks { get; set; } = false;
}

/// <summary>
/// Giao diện quản lý việc tiêm và tiêu thụ các kịch bản lỗi giả lập trên máy X-quang.
/// </summary>
public interface IFaultInjector
{
    /// <summary>Lấy bản sao cấu hình lỗi giả lập hiện hành.</summary>
    FaultConfig CurrentConfig { get; }

    /// <summary>Cấu hình lỗi sẽ xảy ra cho lần chụp X-quang kế tiếp.</summary>
    void InjectNextCaptureFailure(string failureCode, string failureMessage);

    /// <summary>Kiểm tra và tiêu thụ lỗi đã cấu hình cho lần chụp tiếp theo (chỉ kích hoạt một lần).</summary>
    bool TryConsumeNextCaptureFailure(out string? code, out string? message);

    /// <summary>Thiết lập độ trễ giả lập khi gửi webhook kết quả chụp.</summary>
    void SetWebhookDelay(int delayMilliseconds);

    /// <summary>Bật hoặc tắt chế độ mô phỏng mất kết nối / bỏ qua gửi webhook.</summary>
    void SetDropWebhooks(bool drop);

    /// <summary>Xóa toàn bộ cấu hình lỗi giả lập về trạng thái bình thường.</summary>
    void ClearAllFaults();
}

/// <summary>
/// Trình tiêm lỗi đồng bộ hóa bằng khóa (thread-safe) dùng trong môi trường demo và kiểm thử tích hợp.
/// </summary>
public sealed class FaultInjector : IFaultInjector
{
    private readonly object _syncLock = new();
    private readonly FaultConfig _config = new();

    public FaultConfig CurrentConfig
    {
        get
        {
            lock (_syncLock)
            {
                return new FaultConfig
                {
                    NextCaptureFailureCode = _config.NextCaptureFailureCode,
                    NextCaptureFailureMessage = _config.NextCaptureFailureMessage,
                    WebhookDelayMilliseconds = _config.WebhookDelayMilliseconds,
                    DropWebhooks = _config.DropWebhooks
                };
            }
        }
    }

    public void InjectNextCaptureFailure(string failureCode, string failureMessage)
    {
        lock (_syncLock)
        {
            _config.NextCaptureFailureCode = failureCode;
            _config.NextCaptureFailureMessage = failureMessage;
        }
    }

    public bool TryConsumeNextCaptureFailure(out string? code, out string? message)
    {
        lock (_syncLock)
        {
            if (!string.IsNullOrEmpty(_config.NextCaptureFailureCode))
            {
                code = _config.NextCaptureFailureCode;
                message = _config.NextCaptureFailureMessage;
                _config.NextCaptureFailureCode = null;
                _config.NextCaptureFailureMessage = null;
                return true;
            }

            code = null;
            message = null;
            return false;
        }
    }

    public void SetWebhookDelay(int delayMilliseconds)
    {
        lock (_syncLock)
        {
            _config.WebhookDelayMilliseconds = Math.Max(0, delayMilliseconds);
        }
    }

    public void SetDropWebhooks(bool drop)
    {
        lock (_syncLock)
        {
            _config.DropWebhooks = drop;
        }
    }

    public void ClearAllFaults()
    {
        lock (_syncLock)
        {
            _config.NextCaptureFailureCode = null;
            _config.NextCaptureFailureMessage = null;
            _config.WebhookDelayMilliseconds = 0;
            _config.DropWebhooks = false;
        }
    }
}
