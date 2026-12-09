using System.Globalization;
using OZE.Application.Interfaces;
using OZE.Common.Constants;
using OZE.Common.Helpers;
using OZE.Common.Models;

namespace OZE.Application.Helpers
{
    // Tells the receptionists a patient is coming to the desk to pay (Cần thu ngay on Thanh toán). Sent only when the
    // patient really owes something now, with that amount.
    public static class DeskPaymentNotice
    {
        private static readonly CultureInfo Vietnamese = CultureInfo.GetCultureInfo("vi-VN");

        public static async Task SendAsync(
            ICashierRepository? cashierRepository,
            INotificationService? notifications,
            int patientId,
            CancellationToken cancellationToken = default)
        {
            if (cashierRepository == null || notifications == null)
            {
                return;
            }

            var patient = await cashierRepository.GetPatientAsync(patientId, cancellationToken);
            if (patient == null)
            {
                return;
            }

            var today = DateOnly.FromDateTime(ClinicClock.Today);
            var accounts = await cashierRepository.GetAccountsAsync(new[] { patient }, cancellationToken);
            var account = accounts?.FirstOrDefault();
            if (account == null)
            {
                return;
            }

            var waiting = (await cashierRepository.GetSessionsWaitingAtDeskAsync(patientId, today, cancellationToken)
                ?? new List<CashierWaitingSession>()).Select(w => w.StageId).ToHashSet();
            var urgent = CashierCalculator.Urgent(CashierCalculator.ComputePatient(account, today), waiting, today);
            if (urgent == null || urgent.Amount <= 0)
            {
                return;
            }

            await notifications.NotifyRolesAsync(new[] { RoleConstants.ReceptionistRole },
                new NotificationContent(NotificationConstants.Text.PayAtDeskTitle,
                    string.Format(NotificationConstants.Text.PayAtDeskMessage, patient.Name, patient.Code, urgent.Amount.ToString("N0", Vietnamese)),
                    NotificationConstants.Reference.CashierPatient, patientId.ToString()),
                cancellationToken: cancellationToken);
        }
    }
}
