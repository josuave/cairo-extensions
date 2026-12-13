using System;
using System.Net;

namespace CairoDesktop.VirusTotal.Api
{
    public sealed class VirusTotalException : Exception
    {
        public HttpStatusCode? StatusCode { get; }

        /// <summary>
        /// Error code returned by the API, e.g. "WrongCredentialsError" or "QuotaExceededError".
        /// </summary>
        public string ErrorCode { get; }

        public VirusTotalException(string message, HttpStatusCode? statusCode = null, string errorCode = null, Exception inner = null)
            : base(message, inner)
        {
            StatusCode = statusCode;
            ErrorCode = errorCode;
        }

        public bool IsAuthenticationError => StatusCode == HttpStatusCode.Unauthorized || ErrorCode == "WrongCredentialsError" || ErrorCode == "AuthenticationRequiredError";

        public bool IsQuotaError => (int?)StatusCode == 429 || ErrorCode == "QuotaExceededError" || ErrorCode == "TooManyRequestsError";
    }
}
