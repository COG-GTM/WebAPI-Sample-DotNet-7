namespace WebApi.Orders
{
    /// <summary>
    /// Error bodies in the shape of Play's JsonHttpErrorHandler:
    /// {"error":{"requestId":1,"message":"..."}}, plus "details" holding JsError.toJson output for validation failures.
    /// </summary>
    public static class PlayErrors
    {
        private static long _requestId;

        public static IResult BadRequest(string message, IReadOnlyDictionary<string, IReadOnlyList<JsErrorEntry>>? details = null) =>
            Error(StatusCodes.Status400BadRequest, message, details);

        public static IResult NotFound(string message) => Error(StatusCodes.Status404NotFound, message);

        public static IResult Conflict(string message) => Error(StatusCodes.Status409Conflict, message);

        public static IResult UnsupportedMediaType(string message) => Error(StatusCodes.Status415UnsupportedMediaType, message);

        public static IResult InternalServerError(string message) => Error(StatusCodes.Status500InternalServerError, message);

        public static IResult Error(int statusCode, string message, IReadOnlyDictionary<string, IReadOnlyList<JsErrorEntry>>? details = null)
        {
            var requestId = Interlocked.Increment(ref _requestId);
            object body = details is null
                ? new { error = new { requestId, message } }
                : new { error = new { requestId, message, details } };
            return PlayJson.Json(body, statusCode);
        }
    }

    public record PlayErrorBody(PlayError Error);

    public record PlayError(long RequestId, string Message, IReadOnlyDictionary<string, IReadOnlyList<JsErrorEntry>>? Details);

    public record JsErrorEntry(IReadOnlyList<string> Msg, IReadOnlyList<object> Args);
}
