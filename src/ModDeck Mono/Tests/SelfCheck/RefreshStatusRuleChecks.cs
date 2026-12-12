#if SELFCHECK
using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using ArisenStudio.Database;

namespace ArisenStudio.Tests.SelfCheck
{
    /// <summary>
    /// Self-checks for RefreshStatusRule, the status-to-step decision used by DatabaseClient on a refresh.
    /// Responses are canned in memory: no request is sent, no socket is opened, no file is read or written.
    /// </summary>
    internal static class RefreshStatusRuleChecks
    {
        public static void AddTo(List<SelfCheckCase> cases)
        {
            cases.Add(new SelfCheckCase("RefreshStatusRule.Status200WithParserUsesBody", CheckStatus200WithParserUsesBody));
            cases.Add(new SelfCheckCase("RefreshStatusRule.Status200WithoutParserFetchesAgain", CheckStatus200WithoutParserFetchesAgain));
            cases.Add(new SelfCheckCase("RefreshStatusRule.Status304KeepsCache", CheckStatus304KeepsCache));
            cases.Add(new SelfCheckCase("RefreshStatusRule.OtherSuccessFetchesAgain", CheckOtherSuccessFetchesAgain));
            cases.Add(new SelfCheckCase("RefreshStatusRule.ErrorStatusesKeepCache", CheckErrorStatusesKeepCache));
            cases.Add(new SelfCheckCase("RefreshStatusRule.NullResponseKeepsCache", CheckNullResponseKeepsCache));
        }

        private static HttpResponseMessage MakeResponse(HttpStatusCode status)
        {
            return new HttpResponseMessage(status);
        }

        // 200 with a parser: the body is the new data, so the file is not requested a second time.
        private static void CheckStatus200WithParserUsesBody()
        {
            SelfCheckAssert.Equal(RefreshStep.UseResponseBody, RefreshStatusRule.Decide(MakeResponse(HttpStatusCode.OK), true), "200 with a parser gives the body as the new data");
        }

        // 200 without a parser has no way to read the body, so the caller's fetch step runs, as before.
        private static void CheckStatus200WithoutParserFetchesAgain()
        {
            SelfCheckAssert.Equal(RefreshStep.FetchAgain, RefreshStatusRule.Decide(MakeResponse(HttpStatusCode.OK), false), "200 without a parser fetches again");
        }

        // 304 keeps the cached data, and it is not treated as a success.
        private static void CheckStatus304KeepsCache()
        {
            SelfCheckAssert.Equal(RefreshStep.ReturnCached, RefreshStatusRule.Decide(MakeResponse(HttpStatusCode.NotModified), true), "304 keeps the cached data");
        }

        // 2xx statuses other than 200 fetch the file again, as the code did before this change.
        private static void CheckOtherSuccessFetchesAgain()
        {
            SelfCheckAssert.Equal(RefreshStep.FetchAgain, RefreshStatusRule.Decide(MakeResponse(HttpStatusCode.NonAuthoritativeInformation), true), "203 fetches again");
            SelfCheckAssert.Equal(RefreshStep.FetchAgain, RefreshStatusRule.Decide(MakeResponse(HttpStatusCode.NoContent), true), "204 fetches again");
        }

        // Client and server errors keep the cached data, as before.
        private static void CheckErrorStatusesKeepCache()
        {
            SelfCheckAssert.Equal(RefreshStep.ReturnCached, RefreshStatusRule.Decide(MakeResponse(HttpStatusCode.NotFound), true), "404 keeps the cached data");
            SelfCheckAssert.Equal(RefreshStep.ReturnCached, RefreshStatusRule.Decide(MakeResponse(HttpStatusCode.InternalServerError), true), "500 keeps the cached data");
        }

        // No response at all keeps the cached data and does not throw.
        private static void CheckNullResponseKeepsCache()
        {
            SelfCheckAssert.Equal(RefreshStep.ReturnCached, RefreshStatusRule.Decide(null, true), "null response keeps the cached data");
        }
    }
}
#endif
