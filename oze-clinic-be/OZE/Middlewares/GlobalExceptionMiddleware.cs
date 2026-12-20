using System.Net;
using System.Text.Json;
using OZE.Common.Exceptions;
using OZE.Common.Models.Base;

namespace OZE.ProjectBase.Middlewares
{
    public class GlobalExceptionMiddleware
    {
        private readonly RequestDelegate _next;
        private readonly ILogger<GlobalExceptionMiddleware> _logger;
        private readonly IHostEnvironment _env;

        public GlobalExceptionMiddleware(RequestDelegate _next, ILogger<GlobalExceptionMiddleware> logger, IHostEnvironment env)
        {
            this._next = _next;
            _logger = logger;
            _env = env;
        }

        public async Task InvokeAsync(HttpContext context)
        {
            try
            {
                await _next(context);
            }
            catch (Exception ex)
            {
                // A refusal the app meant to give (not found, not allowed, invalid input) is one line; only a real fault gets
                // the stack trace
                if (ex is AppException { StatusCode: < HttpStatusCode.InternalServerError } refused)
                {
                    _logger.LogWarning("{Method} {Path} refused with {StatusCode}: {Message}",
                        context.Request.Method, context.Request.Path, (int)refused.StatusCode, refused.Message);
                }
                else
                {
                    _logger.LogError(ex, "An unhandled exception occurred: {Message}", ex.Message);
                }
                await HandleExceptionAsync(context, ex);
            }
        }

        // SQL Server unique index (2601) or unique constraint (2627)
        private static bool IsUniqueViolation(Exception exception)
        {
            return exception is Microsoft.EntityFrameworkCore.DbUpdateException
                && exception.InnerException is Microsoft.Data.SqlClient.SqlException sql
                && (sql.Number == 2601 || sql.Number == 2627);
        }

        private async Task HandleExceptionAsync(HttpContext context, Exception exception)
        {
            context.Response.ContentType = "application/json";

            var statusCode = HttpStatusCode.InternalServerError;
            string message = "An internal server error occurred.";
            List<string>? errors = null;
            string? code = null;

            if (exception is AppException appException)
            {
                statusCode = appException.StatusCode;
                message = appException.Message;
                code = appException.Code;
            }
            else if (exception is Microsoft.EntityFrameworkCore.DbUpdateConcurrencyException)
            {
                // Two people saved the same record at once (row version check): the later one reloads and tries again
                statusCode = HttpStatusCode.Conflict;
                message = OZE.Common.Constants.ErrorConstants.AppointmentMessage.RecordChangedMeanwhile;
            }
            else if (IsUniqueViolation(exception))
            {
                // Two requests created the same record at once: the database kept one, the other is told plainly
                statusCode = HttpStatusCode.Conflict;
                message = "This record already exists";
            }
            else
            {
                if (_env.IsDevelopment())
                {
                    message = exception.Message;
                    errors = new List<string> { exception.StackTrace ?? string.Empty };
                }
            }

            context.Response.StatusCode = (int)statusCode;

            var response = ApiResponse.FailureResult(message, errors);
            response.Code = code;
            var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

            await context.Response.WriteAsync(JsonSerializer.Serialize(response, options));
        }
    }
}
