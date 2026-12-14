namespace OZE.Common.Constants
{
    // In-app notifications (bảng Notifications, F-CRM-03). Values must match the check constraints in NotificationConfiguration.
    public static class NotificationConstants
    {
        public const string TypeInApp = "InApp";
        public const string ChannelInApp = "InApp";
        public const string DeliverySent = "Sent";

        public const int DefaultPageSize = 20;
        public const int MaxPageSize = 50;

        // What a notification opens when clicked (ReferenceType + ReferenceId)
        public static class Reference
        {
            public const string Appointment = "Appointment";
            public const string ImagingRequest = "ImagingRequest";
            public const string DocumentRequest = "DocumentRequest";
            public const string AppointmentChangeRequest = "AppointmentChangeRequest";
            public const string Examination = "Examination";
            public const string TreatmentPlan = "TreatmentPlan";
            public const string Invoice = "Invoice";
            public const string Payment = "Payment";
            public const string RefundRequest = "RefundRequest";
            public const string LeaveRequest = "LeaveRequest";
            public const string CashSession = "CashSession";
            public const string WorkShift = "WorkShift";
            // ReferenceId is the patient id: the desk opens Thu tiền of that patient
            public const string CashierPatient = "CashierPatient";
        }

        // Texts shown to the user. {0}, {1}... are filled by the caller.
        // An in-app text never names a person (patient, doctor or other staff) and never shows an appointment, invoice,
        // receipt or order code: the notification opens its page (ReferenceType + ReferenceId) for the details.
        // Times, dates, amounts, rooms, services and reasons are fine.
        public static class Text
        {
            // Patient
            public const string AppointmentExpiredTitle = "Lịch hẹn đã bị hủy do quá hạn xác nhận";
            public const string AppointmentExpiredMessage = "Lịch hẹn lúc {0} ngày {1} chưa được phòng khám xác nhận trước giờ khám {2} tiếng nên đã bị hủy. Vui lòng đặt lịch khác hoặc liên hệ phòng khám.";
            public const string AppointmentConfirmedTitle = "Lịch hẹn đã được xác nhận";
            public const string AppointmentConfirmedMessage = "Lịch hẹn của bạn lúc {0} ngày {1} đã được phòng khám xác nhận.";
            public const string AppointmentBookedByClinicTitle = "Phòng khám đã đặt lịch cho bạn";
            public const string AppointmentBookedByClinicMessage = "Bạn có lịch hẹn lúc {0} ngày {1}. Lịch đã được xác nhận.";
            public const string AppointmentRescheduledTitle = "Lịch hẹn đã được đổi";
            public const string AppointmentRescheduledMessage = "Lịch hẹn của bạn đã được đổi sang {0} ngày {1}.";
            public const string AppointmentRescheduledReasonSuffix = " Lý do: {0}";
            public const string AppointmentCancelledTitle = "Lịch hẹn đã bị hủy";
            public const string AppointmentCancelledMessage = "Lịch hẹn lúc {0} ngày {1} đã bị hủy. Lý do: {2}";
            public const string AppointmentShiftEndedTitle = "Lịch hẹn cần đổi giờ";
            // A doctor ended the shift: the patient waiting in the clinic goes to the desk; a booked one reschedules ({0} time, {1} date)
            public const string ShiftEndedWaitingMessage = "Bác sĩ của bạn đã kết thúc ca. Vui lòng đến quầy lễ tân để được chuyển sang bác sĩ khác.";
            public const string ShiftEndedUpcomingMessage = "Bác sĩ của bạn đã kết thúc ca sớm nên lịch hẹn lúc {0} ngày {1} cần đổi. Vui lòng liên hệ quầy lễ tân để đổi lịch.";
            public const string InvoiceCreatedTitle = "Có hóa đơn mới";
            public const string InvoiceCreatedMessage = "Bạn có một hóa đơn mới với số tiền {0}.";
            public const string PaymentConfirmedTitle = "Đã nhận thanh toán";
            public const string PaymentConfirmedMessage = "Phòng khám đã nhận {0} cho hóa đơn của bạn.";
            public const string TransferReceivedTitle = "Đã nhận chuyển khoản";
            public const string TransferReceivedMessage = "Đã nhận {0} qua chuyển khoản, phiếu thu được xác nhận tự động.";
            public const string TransferCheckTitle = "Chuyển khoản cần kiểm tra";
            // {0} amount received, {1} amount on the receipt
            public const string TransferAmountMismatchMessage = "Một khoản chuyển khoản {0} khác số tiền trên phiếu thu ({1}). Phiếu vẫn chờ xác nhận.";
            public const string TransferNotPendingMessage = "Nhận thêm {0} qua chuyển khoản cho một phiếu thu không còn chờ xác nhận.";
            public const string FollowUpProposedTitle = "Bác sĩ hẹn tái khám";
            public const string FollowUpPendingTitle = "Lịch tái khám đang chờ xác nhận";
            public const string FollowUpPendingMessage = "Phòng khám đã xếp lịch tái khám cho bạn lúc {0} ngày {1}. Lễ tân sẽ liên hệ để xác nhận lịch.";
            public const string FollowUpProposedMessage = "Bác sĩ đã hẹn bạn tái khám lúc {0} ngày {1}. Phòng khám sẽ liên hệ để xác nhận lịch.";
            public const string FollowUpReminderTitle = "Nhắc lịch tái khám";
            public const string FollowUpToScheduleTitle = "Có lịch tái khám cần xếp";
            public const string FollowUpToScheduleMessage = "Bác sĩ vừa hẹn một bệnh nhân tái khám ngày {0}. Vui lòng liên hệ bệnh nhân để xếp giờ.";
            public const string YourTurnTitle = "Đến lượt bạn";
            public const string YourTurnMessage = "Số {0}, mời bạn vào {1}.";
            // Receptionist: a patient comes to the desk to pay after the visit (what was done in it)
            public const string PayAtDeskTitle = "Bệnh nhân ra quầy thanh toán";
            public const string EndOfDayNoShowTitle = "Bạn đã lỡ lịch hẹn";
            public const string EndOfDayNoShowMessage = "Lịch hẹn lúc {0} ngày {1} được ghi nhận là không đến. Vui lòng đặt lịch mới nếu bạn vẫn cần khám.";
            public const string EndOfDayCancelledTitle = "Lịch hẹn đã bị hủy cuối ngày";
            public const string EndOfDayCancelledMessage = "Lịch hẹn lúc {0} ngày {1} đã bị hủy: {2}. Vui lòng đặt lịch mới hoặc liên hệ phòng khám.";
            public const string EndOfDayRefundTitle = "Cần hoàn tiền cho lịch bị hủy cuối ngày";
            // {0} date, {1} amount paid
            public const string EndOfDayRefundMessage = "Một lịch hẹn ngày {0} bị hủy cuối ngày khi chưa được khám; bệnh nhân đã trả {1} đ. Vui lòng xử lý hoàn tiền.";
            // {0} amount owed now
            public const string PayAtDeskMessage = "Một bệnh nhân ra quầy thanh toán {0} ₫.";
            public const string YourTurnAtDeskMessage = "Số {0}, mời bạn đến quầy lễ tân để được chỉ phòng.";
            public const string MissedTurnTitle = "Bạn đã lỡ lượt gọi";
            public const string MissedTurnMessage = "Số {0} đã được gọi khi bạn vắng mặt. Bạn vẫn giữ số và sẽ được gọi lại.";
            public const string YourTurnImagingMessage = "Mời bạn vào phòng chụp phim.";
            public const string MissedImagingTurnMessage = "Bạn đã được gọi vào phòng chụp phim khi vắng mặt. Bạn vẫn giữ lượt và sẽ được gọi lại.";
            // Called too many times and never there: the visit is closed as no-show
            public const string NoShowAfterMissedCallsTitle = "Lượt khám đã kết thúc";
            public const string NoShowAfterMissedCallsMessage = "Bạn đã vắng mặt nhiều lần khi được gọi nên lượt khám hôm nay được ghi nhận là không đến. Vui lòng liên hệ lễ tân nếu cần hỗ trợ.";
            public const string CheckedInTitle = "Check-in thành công";
            public const string CheckedInMessage = "Số thứ tự của bạn là {0}.";
            // {0} queue number, {1} room
            public const string CheckedInWithPlaceMessage = "Số thứ tự của bạn là {0}. Khám tại {1}.";
            public const string MovedToDoctorTitle = "Bạn được chuyển bác sĩ";
            // {0} RoomSuffix or empty, {1} queue number
            public const string MovedToDoctorMessage = "Bạn được chuyển sang khám với bác sĩ khác{0}. Số thứ tự của bạn vẫn là {1}.";
            // {0} RoomSuffix or empty, {1} queue number, {2} reason
            public const string MovedToDoctorWithReasonMessage = "Bạn được chuyển sang khám với bác sĩ khác{0}. Lý do: {2}. Số thứ tự của bạn vẫn là {1}.";
            // {0} RoomSuffix or empty; moved at check-in before a number is given (the visit waits for its payment)
            public const string MovedToDoctorNoNumberMessage = "Bạn được chuyển sang khám với bác sĩ khác{0}.";
            public const string RoomSuffix = " tại {0}";
            public const string AppointmentReminderTitle = "Nhắc lịch hẹn ngày mai";
            public const string AppointmentReminderMessage = "Bạn có lịch hẹn lúc {0} ngày {1} tại Nha khoa OZE.";
            public const string ExaminationCompletedTitle = "Đã có phiếu khám";
            public const string ExaminationCompletedMessage = "Phiếu khám ngày {0} đã có trong Sổ khám bệnh.";
            public const string RefundApprovedTitle = "Yêu cầu hoàn tiền đã được duyệt";
            public const string RefundApprovedMessage = "Yêu cầu hoàn {0} của bạn đã được duyệt. Phòng khám sẽ liên hệ để hoàn tiền cho bạn.";
            public const string RefundPaidOutTitle = "Đã hoàn tiền";
            public const string RefundPaidOutMessage = "Phòng khám đã hoàn {0} cho bạn.";
            public const string RefundRejectedTitle = "Yêu cầu hoàn tiền bị từ chối";
            public const string RefundRejectedMessage = "Yêu cầu hoàn tiền của bạn bị từ chối. Lý do: {0}";
            public const string DocumentRequestedTitle = "Bác sĩ yêu cầu bổ sung tài liệu";
            public const string DocumentRequestCancelledTitle = "Bác sĩ đã huỷ yêu cầu bổ sung tài liệu";
            // {0} document name
            public const string DocumentRequestCancelledMessage = "Bác sĩ không cần bạn nộp \"{0}\" nữa.";
            public const string DocumentRequestedMessage = "Bác sĩ cần bạn nộp \"{0}\" cho lượt khám hôm nay. Vui lòng tải lên trong Sổ khám bệnh, mục Phim và tài liệu.";
            public const string TreatmentPlanCreatedForPatientTitle = "Đã lập phương án điều trị";
            // {0} plan name, {1} number of sessions
            public const string TreatmentPlanCreatedForPatientMessage = "Bác sĩ đã lập phương án điều trị \"{0}\" cho bạn gồm {1} buổi điều trị. Bấm để xem chi tiết.";
            public const string TreatmentPlanUpdatedForPatientTitle = "Phương án điều trị đã được cập nhật";
            // {0} plan name, {1} version number, {2} number of sessions
            public const string TreatmentPlanUpdatedForPatientMessage = "Bác sĩ đã cập nhật phương án điều trị \"{0}\" (phiên bản {1}) theo trao đổi trong buổi khám, gồm {2} buổi điều trị. Bấm để xem chi tiết.";
            public const string ShiftAbsentForPatientTitle = "Bác sĩ vắng ca khám của bạn";
            // {0} doctor, {1} shift start, {2} shift end, {3} date, {4} appointment time
            public const string ShiftAbsentForPatientMessage = "{0} không có mặt ca {1}–{2} ngày {3}. Lịch hẹn lúc {4} của bạn bị ảnh hưởng, vui lòng liên hệ phòng khám để đổi lịch.";
            // Title PaymentConfirmedTitle. {0} amount of this receipt on the invoice
            public const string InvoicePaidMessage = "Phòng khám đã nhận {0}, hóa đơn của bạn đã được thanh toán đủ.";

            // Receptionist
            public const string NewOnlineBookingTitle = "Có lịch đặt mới chờ xác nhận";
            // {0} time, {1} date
            public const string NewOnlineBookingMessage = "Bạn có một lịch hẹn mới cần xác nhận lúc {0} ngày {1}. Gọi bệnh nhân để xác nhận.";
            public const string PatientRescheduledTitle = "Bệnh nhân đổi lịch, chờ xác nhận lại";
            public const string PatientRescheduledMessage = "Một lịch hẹn vừa được bệnh nhân đổi sang {0} ngày {1}. Gọi bệnh nhân để xác nhận lại.";
            public const string ChangeRequestedTitle = "Bệnh nhân xin đổi / huỷ lịch";
            // {0} "xin đổi" / "xin huỷ", {1} visit, {2} reason
            public const string ChangeRequestedMessage = "Một bệnh nhân {0} {1}. Lý do: {2}";
            public const string ChangeRequestHandledTitle = "Yêu cầu đổi / huỷ lịch đã được xử lý";
            public const string ChangeRequestHandledMessage = "Lễ tân đã xử lý yêu cầu của bạn cho {0}: {1}.";
            public const string StopTreatmentTitle = "Bệnh nhân muốn ngừng buổi điều trị";
            // {0} visit, {1} plan name, {2} reason
            public const string StopTreatmentMessage = "Một bệnh nhân không muốn làm tiếp {0} ({1}). Lý do: {2}. Lịch hẹn đã huỷ; xem lại phương án điều trị.";
            public const string DoctorDecidedTitle = "Bác sĩ đã xem xét yêu cầu ngừng buổi điều trị";
            public const string DoctorDecidedMessage = "{0}: bác sĩ quyết định {1}. {2}";
            public const string PatientCancelledTitle = "Bệnh nhân tự hủy lịch";
            // {0} time, {1} date, {2} reason
            public const string PatientCancelledMessage = "Một bệnh nhân đã tự hủy lịch lúc {0} ngày {1}. Lý do: {2}";
            public const string CashHandoverTitle = "Bạn được chọn nhận bàn giao ca";
            // {0} cash counted
            public const string CashHandoverMessage = "Một ca thu ngân đã đóng và bàn giao cho bạn. Tiền mặt đếm được: {0}.";
            public const string ShiftEndedReceptionTitle = "Bác sĩ kết thúc ca, còn bệnh nhân cần xử lý";
            // {0} number of patients left
            public const string ShiftEndedReceptionMessage = "Một bác sĩ đã kết thúc ca. Còn {0} bệnh nhân đang chờ hoặc có hẹn cần chuyển bác sĩ hoặc đổi lịch.";

            // Doctor
            public const string NewAppointmentForDoctorTitle = "Bạn có lịch hẹn mới";
            // {0} time, {1} date
            public const string NewAppointmentForDoctorMessage = "Bạn có một lịch hẹn mới lúc {0} ngày {1}.";
            public const string AppointmentMovedAwayTitle = "Lịch hẹn đã chuyển khỏi bạn";
            public const string AppointmentMovedAwayMessage = "Một lịch hẹn lúc {0} ngày {1} đã được đổi hoặc chuyển cho bác sĩ khác.";
            public const string PatientReassignedTitle = "Có bệnh nhân được chuyển sang bạn";
            public const string PatientReassignedMessage = "Một bệnh nhân được chuyển đến phòng của bạn.";
            public const string PatientReferredTitle = "Có bệnh nhân chuyển sang phòng tiểu phẫu";
            public const string PatientReferredMessage = "Một bệnh nhân được chuyển sang hàng chờ của bạn để tiểu phẫu.";
            public const string ImagingCompletedTitle = "Đã có kết quả chụp phim";
            // {0} imaging type
            public const string ImagingCompletedMessage = "Phim {0} của một bệnh nhân đã chụp xong.";
            public const string TreatmentPlanApprovedTitle = "Đã lập phương án điều trị";
            // {0} plan name
            public const string TreatmentPlanApprovedMessage = "Phương án điều trị \"{0}\" đã được lưu. Có thể bắt đầu các buổi điều trị.";
            public const string DocumentSubmittedTitle = "Bệnh nhân đã nộp tài liệu";
            // {0} number of files, {1} document name
            public const string DocumentSubmittedMessage = "Bệnh nhân đã nộp {0} file cho yêu cầu \"{1}\".";

            // Imaging technician
            public const string NewImagingRequestTitle = "Có chỉ định chụp phim mới";
            // {0} imaging type
            public const string NewImagingRequestMessage = "Có chỉ định chụp {0} mới vừa được gửi.";
            public const string ImagingCancelledTitle = "Chỉ định chụp phim đã bị hủy";
            // {0} imaging type, {1} reason
            public const string ImagingCancelledMessage = "Một chỉ định chụp {0} đã bị hủy. Lý do: {1}";

            // Clinic manager
            public const string NewLeaveRequestTitle = "Có đơn nghỉ phép chờ duyệt";
            // {0} slot, {1} date, {2} reason
            public const string NewLeaveRequestMessage = "Một nhân viên xin nghỉ {0} ngày {1}. Lý do: {2}";
            public const string NewRefundRequestTitle = "Có yêu cầu hoàn tiền chờ duyệt";
            public const string ReceiptReportedTitle = "Lễ tân báo phiếu thu ghi sai";
            // {0} amount, {1} what the receptionist wrote
            public const string ReceiptReportedMessage = "Một phiếu thu ({0}) được báo ghi sai: {1}";
            // No receipt code, patient or doctor name: {0} the reason the receptionist gave
            public const string ReceiptUndoneTitle = "Lễ tân hoàn tác một phiếu thu";
            public const string ReceiptUndoneMessage = "Một phiếu thu vừa được hoàn tác. Lý do: {0}";
            // {0} amount, {1} reason
            public const string NewRefundRequestMessage = "Có yêu cầu hoàn {0}. Lý do: {1}";
            public const string CashDifferenceTitle = "Bàn giao ca có chênh lệch tiền mặt";
            // {0} difference, {1} notes
            public const string CashDifferenceMessage = "Một ca thu ngân lệch {0} so với sổ sách. Ghi chú: {1}";

            // Staff
            public const string LeaveApprovedTitle = "Đơn nghỉ phép đã được duyệt";
            public const string LeaveApprovedMessage = "Đơn nghỉ {0} ngày {1} của bạn đã được duyệt.{2}";
            public const string LeaveSubstituteSuffix = " Đã có người làm thay.";
            public const string SubstituteAssignedTitle = "Bạn được xếp làm thay ca";
            // {0} slot, {1} date
            public const string SubstituteAssignedMessage = "Bạn được xếp làm thay một ca {0} ngày {1}.";
            public const string LeaveRejectedTitle = "Đơn nghỉ phép bị từ chối";
            public const string LeaveRejectedMessage = "Đơn nghỉ {0} ngày {1} bị từ chối. Lý do: {2}";
            public const string RefundDecidedForRequesterTitle = "Yêu cầu hoàn tiền đã có kết quả";
            // {0} outcome
            public const string RefundDecidedForRequesterMessage = "Yêu cầu hoàn tiền bạn gửi: {0}.";
            public const string WorkShiftAssignedTitle = "Bạn được xếp ca làm";
            public const string WorkShiftAssignedMessage = "Ca {0}–{1} ngày {2}{3}.";
            public const string WorkShiftChangedTitle = "Ca làm của bạn đã thay đổi";
            public const string WorkShiftChangedMessage = "Ca ngày {0} đổi thành {1}–{2}{3}.";
            public const string WorkShiftRemovedTitle = "Ca làm của bạn đã bị xóa";
            public const string WorkShiftRemovedMessage = "Ca {0}–{1} ngày {2} đã bị xóa khỏi lịch của bạn.";

            // A service was turned off while booked appointments still use it.
            // Receptionist: {0} service name, {1} number of upcoming appointments
            public const string ServiceDeactivatedForDeskTitle = "Dịch vụ đã ngưng hoạt động";
            public const string ServiceDeactivatedForDeskMessage = "Dịch vụ {0} đã ngưng hoạt động. Có {1} lịch hẹn sắp tới dùng dịch vụ này cần liên hệ bệnh nhân để xử lý.";
            // Patient: {0} service name, {1} "lúc HH:mm " or empty when the appointment has no time, {2} date
            public const string ServiceDeactivatedForPatientTitle = "Dịch vụ trong lịch hẹn đã ngưng cung cấp";
            public const string ServiceDeactivatedForPatientMessage = "Lịch hẹn {1}ngày {2} của bạn có dịch vụ {0} mà phòng khám không còn cung cấp. Phòng khám sẽ liên hệ với bạn để sắp xếp lại.";
        }
    }
}
