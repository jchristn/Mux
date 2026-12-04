namespace Test.Shared.Suites
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Net.Http;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;
    using Microsoft.Data.Sqlite;
    using Mux.Server.Administration;
    using Mux.Server.Exceptions;
    using Mux.Server.Models;
    using Test.Shared.Support;
    using Touchstone.Core;

    /// <summary>
    /// Touchstone suite for request history (ENDPOINT_SYNC_PLAN.md P3.3, audit rows BA-27 and BA-29): capture in
    /// PostRouting, header and query redaction, excluded bodies, truncation, the five routes with the ErrorResponse and
    /// Page shapes, opt-out, retention, and the requests.db schema_version migrations.
    /// </summary>
    public static class RequestHistorySuite
    {
        #region Private-Members

        private const string Suite = "RequestHistory";
        private const string Key = "mux_RequestHistorySuiteKey0123456789abcd";

        #endregion

        #region Public-Methods

        /// <summary>
        /// Builds the suite descriptor.
        /// </summary>
        /// <returns>A <see cref="TestSuiteDescriptor"/>.</returns>
        public static TestSuiteDescriptor Create()
        {
            return new TestSuiteDescriptor(Suite, "Request history: capture, redaction, excluded bodies, five routes", new List<TestCaseDescriptor>
            {
                new TestCaseDescriptor(Suite, "CapturesApiCalls", "API calls are recorded with the request id, status, scheme, and timing; the health probe is not", CapturesApiCallsAsync),
                new TestCaseDescriptor(Suite, "RedactsCredentials", "Authorization, Cookie, token-like headers, and credential query parameters are redacted", RedactsCredentialsAsync),
                new TestCaseDescriptor(Suite, "ExcludedBodies", "Sign-in, Mux Cloud sign-in, tickets, settings writes, endpoint sync, and conversation routes keep lengths only", ExcludedBodiesAsync),
                new TestCaseDescriptor(Suite, "TruncatesBodies", "Bodies longer than rest.requestHistory.maxBodyBytes are cut and marked", TruncatesBodiesAsync),
                new TestCaseDescriptor(Suite, "FiveRoutes", "List (paged, filtered, sorted), read, delete, delete by filter, and summary with every bucket", FiveRoutesAsync),
                new TestCaseDescriptor(Suite, "ErrorShapes", "401, 400 with field errors, and 404 use ErrorResponse", ErrorShapesAsync),
                new TestCaseDescriptor(Suite, "OptOutReturnsEmpty", "With request history off nothing is recorded and lists are empty", OptOutReturnsEmptyAsync),
                new TestCaseDescriptor(Suite, "RetentionPrunes", "Entries past the retention window or the count limit are pruned", RetentionPrunesAsync),
                new TestCaseDescriptor(Suite, "SchemaMigrations", "requests.db records each migration in schema_version and reopens idempotently", SchemaMigrationsAsync)
            });
        }

        #endregion

        #region Private-Methods

        private static async Task CapturesApiCallsAsync(CancellationToken ct)
        {
            using LocalServerFixture f = LocalServerFixture.Start(Key);
            AdminApiResult call = await AdminApi.CallAsync(f, HttpMethod.Get, "/v3.0/api/settings/fields", null, ct).ConfigureAwait(false);
            MuxAssert.AreEqual(200, call.Status, "fields read");
            await AdminApi.CallAsync(f, HttpMethod.Get, "/v3.0/api/health", null, ct).ConfigureAwait(false);
            JsonElement? entry = await AdminApi.WaitForItemAsync(f, "/v3.0/api/request-history?pageSize=100", i => AdminApi.Str(i, "requestId") == call.RequestId, ct).ConfigureAwait(false);
            MuxAssert.IsNotNull(entry, "the call is recorded under its X-Request-Id");
            JsonElement e = entry!.Value;
            MuxAssert.AreEqual("GET", AdminApi.Str(e, "method"), "method");
            MuxAssert.AreEqual("/v3.0/api/settings/fields", AdminApi.Str(e, "path"), "path");
            MuxAssert.AreEqual(200, e.GetProperty("statusCode").GetInt32(), "status");
            MuxAssert.AreEqual("bearer", AdminApi.Str(e, "authScheme"), "scheme");
            MuxAssert.IsFalse(e.GetProperty("isRelayed").GetBoolean(), "local call");
            MuxAssert.IsTrue(AdminApi.Str(e, "id").StartsWith("rqh_", StringComparison.Ordinal), "PrettyId with the rqh_ prefix");
            MuxAssert.IsFalse(e.TryGetProperty("requestHeaders", out JsonElement _), "lists omit headers");
            AdminApiResult health = await AdminApi.CallAsync(f, HttpMethod.Get, "/v3.0/api/request-history?pathContains=/health", null, ct).ConfigureAwait(false);
            MuxAssert.AreEqual(0, health.Body.GetProperty("totalCount").GetInt32(), "the health probe is not recorded");

            Dictionary<string, string> relay = new Dictionary<string, string> { ["X-Mux-Relay"] = "cloud" };
            AdminApiResult relayed = await AdminApi.CallAsync(f, HttpMethod.Get, "/v3.0/api/audit", null, Key, relay, ct).ConfigureAwait(false);
            JsonElement? marked = await AdminApi.WaitForItemAsync(f, "/v3.0/api/request-history?isRelayed=true", i => AdminApi.Str(i, "requestId") == relayed.RequestId, ct).ConfigureAwait(false);
            MuxAssert.IsNotNull(marked, "a relayed call is marked isRelayed");
        }

        private static async Task RedactsCredentialsAsync(CancellationToken ct)
        {
            using LocalServerFixture f = LocalServerFixture.Start(Key);
            Dictionary<string, string> headers = new Dictionary<string, string> { ["X-Api-Token"] = "tok-secret-value", ["Cookie"] = "mux_session_1=abc", ["X-Visible"] = "plain" };
            AdminApiResult call = await AdminApi.CallAsync(f, HttpMethod.Get, "/v3.0/api/audit?ticket=tkt-secret&pageSize=5", null, Key, headers, ct).ConfigureAwait(false);
            JsonElement? listed = await AdminApi.WaitForItemAsync(f, "/v3.0/api/request-history", i => AdminApi.Str(i, "requestId") == call.RequestId, ct).ConfigureAwait(false);
            MuxAssert.IsNotNull(listed, "recorded");
            AdminApiResult read = await AdminApi.CallAsync(f, HttpMethod.Get, "/v3.0/api/request-history/" + AdminApi.Str(listed!.Value, "id"), null, ct).ConfigureAwait(false);
            MuxAssert.AreEqual(200, read.Status, "read");
            MuxAssert.DoesNotContain(Key, read.Text, "the bearer key is never stored");
            MuxAssert.DoesNotContain("tok-secret-value", read.Text, "token-like headers are redacted");
            MuxAssert.DoesNotContain("abc", AdminApi.Str(read.Body.GetProperty("requestHeaders"), "Cookie"), "cookies are redacted");
            MuxAssert.DoesNotContain("tkt-secret", read.Text, "credential query parameters are redacted");
            MuxAssert.AreEqual(RequestCapturePolicy.Redacted, AdminApi.Str(read.Body.GetProperty("requestHeaders"), "Authorization"), "Authorization redacted");
            MuxAssert.AreEqual("plain", AdminApi.Str(read.Body.GetProperty("requestHeaders"), "X-Visible"), "other headers kept");
            MuxAssert.Contains("ticket=(redacted)", AdminApi.Str(read.Body, "query"), "the ticket parameter is redacted in place");
            MuxAssert.Contains("pageSize=5", AdminApi.Str(read.Body, "query"), "other parameters kept");
        }

        private static async Task ExcludedBodiesAsync(CancellationToken ct)
        {
            using LocalServerFixture f = LocalServerFixture.Start(Key);
            AdminApiResult signIn = await AdminApi.CallAsync(f, HttpMethod.Post, "/v3.0/api/session", "{\"ApiKey\":\"" + Key + "\"}", null, null, ct).ConfigureAwait(false);
            AdminApiResult ticket = await AdminApi.CallAsync(f, HttpMethod.Post, "/v3.0/api/ws-tickets", null, ct).ConfigureAwait(false);
            AdminApiResult sync = await AdminApi.CallAsync(f, HttpMethod.Post, "/v3.0/api/endpoint-sync/unlock", "{\"wrappedKey\":\"sync-secret-material\"}", ct).ConfigureAwait(false);
            AdminApiResult settings = await AdminApi.CallAsync(f, HttpMethod.Patch, "/v3.0/api/settings", "{\"rest\":{\"apiKey\":\"mux_NewKeyValue0123456789abcdef\"}}", ct).ConfigureAwait(false);
            AdminApiResult kept = await AdminApi.CallAsync(f, HttpMethod.Post, "/v3.0/api/not-a-route", "{\"note\":\"keep-me\"}", ct).ConfigureAwait(false);
            foreach (AdminApiResult excluded in new AdminApiResult[] { signIn, ticket, sync, settings })
            {
                JsonElement? item = await AdminApi.WaitForItemAsync(f, "/v3.0/api/request-history?pageSize=100", i => AdminApi.Str(i, "requestId") == excluded.RequestId, ct).ConfigureAwait(false);
                MuxAssert.IsNotNull(item, "recorded " + excluded.RequestId);
                MuxAssert.IsTrue(item!.Value.GetProperty("bodiesExcluded").GetBoolean(), "bodies excluded for " + AdminApi.Str(item.Value, "path"));
                AdminApiResult read = await AdminApi.CallAsync(f, HttpMethod.Get, "/v3.0/api/request-history/" + AdminApi.Str(item.Value, "id"), null, ct).ConfigureAwait(false);
                MuxAssert.AreEqual(string.Empty, AdminApi.Str(read.Body, "requestBody"), "no request body for " + AdminApi.Str(item.Value, "path"));
                MuxAssert.AreEqual(string.Empty, AdminApi.Str(read.Body, "responseBody"), "no response body for " + AdminApi.Str(item.Value, "path"));
                MuxAssert.DoesNotContain(Key, read.Text, "no key");
                MuxAssert.DoesNotContain("sync-secret-material", read.Text, "no sync material");
                MuxAssert.DoesNotContain("mux_NewKeyValue", read.Text, "no new key");
            }

            string ticketValue = AdminApi.Str(ticket.Body, "ticket");
            AdminApiResult all = await AdminApi.CallAsync(f, HttpMethod.Get, "/v3.0/api/request-history?pageSize=100", null, ct).ConfigureAwait(false);
            MuxAssert.IsTrue(ticketValue.Length > 0, "a ticket was issued");
            MuxAssert.DoesNotContain(ticketValue, all.Text, "the issued ticket is never stored");

            JsonElement? keptItem = await AdminApi.WaitForItemAsync(f, "/v3.0/api/request-history?pageSize=100", i => AdminApi.Str(i, "requestId") == kept.RequestId, ct).ConfigureAwait(false);
            AdminApiResult keptRead = await AdminApi.CallAsync(f, HttpMethod.Get, "/v3.0/api/request-history/" + AdminApi.Str(keptItem!.Value, "id"), null, ct).ConfigureAwait(false);
            MuxAssert.IsFalse(keptRead.Body.GetProperty("bodiesExcluded").GetBoolean(), "other routes keep bodies");
            MuxAssert.Contains("keep-me", AdminApi.Str(keptRead.Body, "requestBody"), "request body kept");
            MuxAssert.Contains("NotFound", AdminApi.Str(keptRead.Body, "responseBody"), "response body kept");

            foreach (string path in new string[] { "/v3.0/api/cloud/login", "/v3.0/api/chat/stream", "/v3.0/api/sessions/x", "/v3.0/api/runs", "/v3.0/api/endpoints/export/unmasked", "/v3.0/api/bootstrap-codes" })
            {
                MuxAssert.IsTrue(RequestCapturePolicy.BodiesExcluded("POST", path), path + " excluded");
            }

            MuxAssert.IsFalse(RequestCapturePolicy.BodiesExcluded("GET", "/v3.0/api/settings"), "the masked settings read is kept");
            MuxAssert.IsFalse(RequestCapturePolicy.BodiesExcluded("GET", "/v3.0/api/sessionsx"), "prefixes match whole segments");
        }

        private static async Task TruncatesBodiesAsync(CancellationToken ct)
        {
            using LocalServerFixture f = LocalServerFixture.Start(Key, rest => rest.RequestHistory.MaxBodyBytes = 16);
            AdminApiResult call = await AdminApi.CallAsync(f, HttpMethod.Post, "/v3.0/api/not-a-route", "{\"note\":\"0123456789012345678901234567890123456789\"}", ct).ConfigureAwait(false);
            JsonElement? item = await AdminApi.WaitForItemAsync(f, "/v3.0/api/request-history", i => AdminApi.Str(i, "requestId") == call.RequestId, ct).ConfigureAwait(false);
            AdminApiResult read = await AdminApi.CallAsync(f, HttpMethod.Get, "/v3.0/api/request-history/" + AdminApi.Str(item!.Value, "id"), null, ct).ConfigureAwait(false);
            MuxAssert.AreEqual(16, AdminApi.Str(read.Body, "requestBody").Length, "request body cut to 16 bytes");
            MuxAssert.IsTrue(read.Body.GetProperty("requestBodyTruncated").GetBoolean(), "marked truncated");
            MuxAssert.IsTrue(read.Body.GetProperty("responseBodyTruncated").GetBoolean(), "response marked truncated");
            MuxAssert.IsTrue(read.Body.GetProperty("requestBytes").GetInt64() > 16, "the full length is kept");
        }

        private static async Task FiveRoutesAsync(CancellationToken ct)
        {
            using LocalServerFixture f = LocalServerFixture.Start(Key);
            List<string> ids = new List<string>();
            for (int i = 0; i < 5; i++)
            {
                AdminApiResult call = await AdminApi.CallAsync(f, HttpMethod.Get, "/v3.0/api/missing-" + i, null, ct).ConfigureAwait(false);
                MuxAssert.AreEqual(404, call.Status, "404 for an unknown route");
                ids.Add(call.RequestId);
            }

            JsonElement? last = await AdminApi.WaitForItemAsync(f, "/v3.0/api/request-history?pageSize=100", i => AdminApi.Str(i, "requestId") == ids[4], ct).ConfigureAwait(false);
            MuxAssert.IsNotNull(last, "the last call is recorded");

            AdminApiResult page = await AdminApi.CallAsync(f, HttpMethod.Get, "/v3.0/api/request-history?pathContains=missing-&pageSize=2&pageNumber=2&sortBy=path&sortDir=asc", null, ct).ConfigureAwait(false);
            MuxAssert.AreEqual(200, page.Status, "list");
            MuxAssert.AreEqual(5, page.Body.GetProperty("totalCount").GetInt32(), "totalCount");
            MuxAssert.AreEqual(3, page.Body.GetProperty("totalPages").GetInt32(), "totalPages");
            MuxAssert.AreEqual(2, page.Body.GetProperty("pageNumber").GetInt32(), "pageNumber");
            MuxAssert.AreEqual(2, page.Body.GetProperty("pageSize").GetInt32(), "pageSize");
            List<string> paths = page.Body.GetProperty("items").EnumerateArray().Select(i => AdminApi.Str(i, "path")).ToList();
            MuxAssert.AreEqual("/v3.0/api/missing-2,/v3.0/api/missing-3", String.Join(",", paths), "sorted by path ascending, page 2");

            AdminApiResult failed = await AdminApi.CallAsync(f, HttpMethod.Get, "/v3.0/api/request-history?failed=true&statusCode=404&method=get", null, ct).ConfigureAwait(false);
            MuxAssert.IsTrue(failed.Body.GetProperty("totalCount").GetInt32() >= 5, "status and method filters");

            AdminApiResult read = await AdminApi.CallAsync(f, HttpMethod.Get, "/v3.0/api/request-history/" + AdminApi.Str(last!.Value, "id"), null, ct).ConfigureAwait(false);
            MuxAssert.AreEqual(200, read.Status, "read");
            MuxAssert.IsTrue(read.Body.TryGetProperty("requestHeaders", out JsonElement _), "read carries headers");

            AdminApiResult deleted = await AdminApi.CallAsync(f, HttpMethod.Delete, "/v3.0/api/request-history/" + AdminApi.Str(last.Value, "id"), null, ct).ConfigureAwait(false);
            MuxAssert.AreEqual(204, deleted.Status, "delete answers 204");
            AdminApiResult gone = await AdminApi.CallAsync(f, HttpMethod.Get, "/v3.0/api/request-history/" + AdminApi.Str(last.Value, "id"), null, ct).ConfigureAwait(false);
            MuxAssert.AreEqual(404, gone.Status, "deleted entry is gone");

            AdminApiResult byFilter = await AdminApi.CallAsync(f, HttpMethod.Delete, "/v3.0/api/request-history?pathContains=missing-", null, ct).ConfigureAwait(false);
            MuxAssert.AreEqual(200, byFilter.Status, "delete by filter");
            MuxAssert.AreEqual(4, byFilter.Body.GetProperty("deletedCount").GetInt32(), "the other four deleted");

            DateTime to = DateTime.UtcNow.AddMinutes(1);
            DateTime from = to.AddHours(-3);
            AdminApiResult summary = await AdminApi.CallAsync(f, HttpMethod.Get, "/v3.0/api/request-history/summary?fromUtc=" + Uri.EscapeDataString(from.ToString("o")) + "&toUtc=" + Uri.EscapeDataString(to.ToString("o")) + "&bucketMinutes=30", null, ct).ConfigureAwait(false);
            MuxAssert.AreEqual(200, summary.Status, "summary " + summary.Text);
            MuxAssert.AreEqual(6, summary.Body.GetProperty("buckets").GetArrayLength(), "every bucket, empty ones included");
            long total = summary.Body.GetProperty("totalCount").GetInt64();
            long sum = summary.Body.GetProperty("buckets").EnumerateArray().Sum(b => b.GetProperty("successCount").GetInt64() + b.GetProperty("failureCount").GetInt64());
            MuxAssert.IsTrue(total > 0, "the remaining calls are counted");
            MuxAssert.AreEqual(total, sum, "bucket counts add up to the total");
        }

        private static async Task ErrorShapesAsync(CancellationToken ct)
        {
            using LocalServerFixture f = LocalServerFixture.Start(Key);
            AdminApiResult anonymous = await AdminApi.CallAsync(f, HttpMethod.Get, "/v3.0/api/request-history", null, null, null, ct).ConfigureAwait(false);
            MuxAssert.AreEqual(401, anonymous.Status, "401 without a credential");
            MuxAssert.AreEqual(ErrorCodes.Unauthorized, AdminApi.Str(anonymous.Body, "code"), "ErrorResponse code");
            MuxAssert.AreEqual(anonymous.RequestId, AdminApi.Str(anonymous.Body, "requestId"), "requestId echoed");
            MuxAssert.IsFalse(anonymous.Body.TryGetProperty("error", out JsonElement _), "no legacy error key");

            AdminApiResult bad = await AdminApi.CallAsync(f, HttpMethod.Get, "/v3.0/api/request-history?pageSize=5000", null, ct).ConfigureAwait(false);
            MuxAssert.AreEqual(400, bad.Status, "400 for a bad page size");
            MuxAssert.AreEqual("pageSize", AdminApi.Str(bad.Body.GetProperty("errors")[0], "field"), "the field is named");
            AdminApiResult sort = await AdminApi.CallAsync(f, HttpMethod.Get, "/v3.0/api/request-history?sortBy=nope", null, ct).ConfigureAwait(false);
            MuxAssert.AreEqual("UnsupportedSort", AdminApi.Str(sort.Body.GetProperty("errors")[0], "code"), "unsupported sort");
            AdminApiResult range = await AdminApi.CallAsync(f, HttpMethod.Get, "/v3.0/api/request-history?fromUtc=2026-12-02T00:00:00Z&toUtc=2026-12-01T00:00:00Z", null, ct).ConfigureAwait(false);
            MuxAssert.AreEqual("toUtc", AdminApi.Str(range.Body, "field"), "inverted range");
            AdminApiResult missing = await AdminApi.CallAsync(f, HttpMethod.Get, "/v3.0/api/request-history/rqh_missing", null, ct).ConfigureAwait(false);
            MuxAssert.AreEqual(404, missing.Status, "404 for an unknown id");
            MuxAssert.AreEqual(ErrorCodes.NotFound, AdminApi.Str(missing.Body, "code"), "NotFound code");
        }

        private static async Task OptOutReturnsEmptyAsync(CancellationToken ct)
        {
            using LocalServerFixture f = LocalServerFixture.Start(Key, rest => rest.RequestHistory.Enabled = false);
            await AdminApi.CallAsync(f, HttpMethod.Get, "/v3.0/api/audit", null, ct).ConfigureAwait(false);
            await Task.Delay(200, ct).ConfigureAwait(false);
            AdminApiResult page = await AdminApi.CallAsync(f, HttpMethod.Get, "/v3.0/api/request-history", null, ct).ConfigureAwait(false);
            MuxAssert.AreEqual(200, page.Status, "list still answers");
            MuxAssert.AreEqual(0, page.Body.GetProperty("items").GetArrayLength(), "empty page");
            MuxAssert.AreEqual(0, page.Body.GetProperty("totalCount").GetInt32(), "nothing recorded");
            PagedResult<RequestHistoryEntry> stored = await f.Server.Admin.RequestHistory!.ListAsync(new RequestHistoryFilter(), new ListQuery(), ct).ConfigureAwait(false);
            MuxAssert.AreEqual(0L, stored.TotalCount, "nothing in requests.db");
            AdminApiResult summary = await AdminApi.CallAsync(f, HttpMethod.Get, "/v3.0/api/request-history/summary?bucketMinutes=60", null, ct).ConfigureAwait(false);
            MuxAssert.AreEqual(24, summary.Body.GetProperty("buckets").GetArrayLength(), "summary still has every bucket");
            MuxAssert.AreEqual(0, summary.Body.GetProperty("totalCount").GetInt32(), "all empty");
        }

        private static async Task RetentionPrunesAsync(CancellationToken ct)
        {
            string root = Path.Combine(Path.GetTempPath(), "mux-rqh-" + Guid.NewGuid().ToString("N"));
            try
            {
                using RequestsDatabase db = new RequestsDatabase(Path.Combine(root, RequestsDatabase.FileName));
                RequestHistoryStore store = new RequestHistoryStore(db);
                await store.InsertAsync(new RequestHistoryEntry { Id = "rqh_old", Method = "GET", Path = "/v3.0/api/x", CreatedUtc = DateTime.UtcNow.AddDays(-10) }, ct).ConfigureAwait(false);
                for (int i = 0; i < 5; i++)
                {
                    await store.InsertAsync(new RequestHistoryEntry { Id = "rqh_new" + i, Method = "GET", Path = "/v3.0/api/x", CreatedUtc = DateTime.UtcNow.AddMinutes(-i) }, ct).ConfigureAwait(false);
                }

                int pruned = await store.PruneAsync(7, 3, ct).ConfigureAwait(false);
                MuxAssert.AreEqual(3, pruned, "one by age, two by count");
                PagedResult<RequestHistoryEntry> left = await store.ListAsync(new RequestHistoryFilter(), new ListQuery(), ct).ConfigureAwait(false);
                MuxAssert.AreEqual("rqh_new0,rqh_new1,rqh_new2", String.Join(",", left.Items.Select(e => e.Id)), "the newest three remain");
            }
            finally
            {
                try { Directory.Delete(root, true); } catch (Exception) { }
            }
        }

        private static async Task SchemaMigrationsAsync(CancellationToken ct)
        {
            string root = Path.Combine(Path.GetTempPath(), "mux-rqh-" + Guid.NewGuid().ToString("N"));
            string file = Path.Combine(root, RequestsDatabase.FileName);
            try
            {
                List<string> logged = new List<string>();
                using (RequestsDatabase first = new RequestsDatabase(file, logged.Add))
                {
                    MuxAssert.AreEqual(RequestsDatabase.Migrations[RequestsDatabase.Migrations.Count - 1].Version, first.SchemaVersion, "migrated to the latest version");
                }

                MuxAssert.AreEqual(RequestsDatabase.Migrations.Count, logged.Count, "each applied migration is logged");
                logged.Clear();
                using (RequestsDatabase second = new RequestsDatabase(file, logged.Add))
                {
                    MuxAssert.AreEqual(0, logged.Count, "reopening applies nothing");
                    await using SqliteConnection connection = await second.OpenAsync(ct).ConfigureAwait(false);
                    await using SqliteCommand command = connection.CreateCommand();
                    command.CommandText = "SELECT COUNT(*) FROM schema_version;";
                    MuxAssert.AreEqual(RequestsDatabase.Migrations.Count, Convert.ToInt32(await command.ExecuteScalarAsync(ct).ConfigureAwait(false)), "one schema_version row per migration");
                }

                int previous = 0;
                foreach (SchemaMigration migration in RequestsDatabase.Migrations)
                {
                    MuxAssert.IsTrue(migration.Version > previous, "versions ascend");
                    previous = migration.Version;
                }
            }
            finally
            {
                try { Directory.Delete(root, true); } catch (Exception) { }
            }
        }

        #endregion
    }
}
