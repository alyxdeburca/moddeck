using System.Net;
using System.Net.Http;

namespace ArisenStudio.Database
{
    /// <summary>
    /// What DatabaseClient does with the answer to the conditional GET made for a cached file.
    /// </summary>
    internal enum RefreshStep
    {
        /// <summary>
        /// Keep the cached data: 304 Not Modified, another non-success status, or no response.
        /// </summary>
        ReturnCached,

        /// <summary>
        /// A 200 response with a parser: its body is the new data.
        /// </summary>
        UseResponseBody,

        /// <summary>
        /// Fetch the file again with the caller's fetch step: another 2xx status (for example 203 or 204),
        /// or a 200 response when the caller has no parser.
        /// </summary>
        FetchAgain
    }

    /// <summary>
    /// Pure decision from the status of the conditional GET to the refresh step. It reads the status only,
    /// makes no request and keeps no state.
    /// </summary>
    internal static class RefreshStatusRule
    {
        /// <summary>
        /// Maps the response of the conditional GET to the refresh step.
        /// </summary>
        /// <param name="response">The response to the conditional GET. May be null.</param>
        /// <param name="hasParser">True when the caller gave a parser that turns the body into the data.</param>
        /// <returns>The step to take.</returns>
        public static RefreshStep Decide(HttpResponseMessage response, bool hasParser)
        {
            if (response == null)
            {
                return RefreshStep.ReturnCached;
            }

            if (response.StatusCode == HttpStatusCode.OK)
            {
                return hasParser ? RefreshStep.UseResponseBody : RefreshStep.FetchAgain;
            }

            if (response.IsSuccessStatusCode)
            {
                return RefreshStep.FetchAgain;
            }

            // Includes 304 Not Modified, which is not a success status.
            return RefreshStep.ReturnCached;
        }
    }
}
