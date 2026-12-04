namespace Test.Shared.Suites
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Net.Http;
    using System.Text;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Localization;
    using Mux.Server.Exceptions;
    using Mux.Server.Http;
    using Mux.Server.Models;
    using Test.Shared.Support;
    using Touchstone.Core;

    /// <summary>
    /// Server error messages follow the client's <c>Accept-Language</c> (ENDPOINT_SYNC_PLAN.md task P4.2) while
    /// <c>code</c>, <c>detailCode</c>, and the request id stay stable, and a client that asks for nothing (or for
    /// English) gets the server's English message unchanged.
    /// </summary>
    public static class LocalizedErrorsSuite
    {
        private const string SuiteId = "LocalizedErrors";

        /// <summary>
        /// Builds the suite descriptor.
        /// </summary>
        /// <returns>A <see cref="TestSuiteDescriptor"/>.</returns>
        public static TestSuiteDescriptor Create()
        {
            return new TestSuiteDescriptor(SuiteId, "Localized server errors", new List<TestCaseDescriptor>
            {
                new TestCaseDescriptor(SuiteId, "EveryCodeHasText", "Every ErrorCodes value has errors.<code> text in every product locale", (CancellationToken ct) =>
                {
                    List<string> codes = typeof(ErrorCodes).GetFields().Where(f => f.IsLiteral).Select(f => (string)f.GetRawConstantValue()!).ToList();
                    MuxAssert.IsTrue(codes.Count >= 18, "codes found");
                    foreach (LocaleInfo locale in LocaleRegistry.Product)
                    {
                        IReadOnlyDictionary<string, string> map = TextCatalog.ForLocale(locale.Code);
                        foreach (string code in codes)
                        {
                            MuxAssert.IsTrue(map.ContainsKey(ErrorLocalizer.CodePrefix + code), locale.Code + " has errors." + code);
                        }
                    }

                    return Task.CompletedTask;
                }),

                new TestCaseDescriptor(SuiteId, "ApplyKeepsStableFields", "Localizing replaces messages only; code, detailCode, field, and requestId stay", (CancellationToken ct) =>
                {
                    ErrorResponse error = new ErrorResponse
                    {
                        Code = ErrorCodes.ValidationFailed,
                        Message = "name is required.",
                        RequestId = "req-1",
                        Field = "name",
                        Errors = new List<FieldError> { new FieldError { Field = "name", Code = "Required", Message = "name is required." }, new FieldError { Field = "x", Code = "Unmapped", Message = "x is odd." } }
                    };
                    MuxAssert.IsFalse(ErrorLocalizer.Apply(error, ErrorLocalizer.ForHeader("en-US,en;q=0.9")), "English changes nothing");
                    MuxAssert.AreEqual("name is required.", error.Message, "English message kept");
                    MuxAssert.IsTrue(ErrorLocalizer.Apply(error, ErrorLocalizer.ForHeader("de-DE")), "German applies");
                    MuxAssert.AreEqual("Einige Felder sind ungültig.", error.Message, "top-level text for the code");
                    MuxAssert.AreEqual("Dieses Feld ist erforderlich.", error.Errors![0].Message, "field text for its code");
                    MuxAssert.AreEqual("x is odd.", error.Errors[1].Message, "unknown field code keeps English");
                    MuxAssert.AreEqual(ErrorCodes.ValidationFailed, error.Code, "code stable");
                    MuxAssert.AreEqual("req-1", error.RequestId, "request id stable");
                    MuxAssert.AreEqual("name", error.Field, "field stable");
                    return Task.CompletedTask;
                }),

                Hub("HttpLocalized", "A request with Accept-Language gets a localized message and Content-Language; the code is unchanged", async (EndpointTestHub hub, CancellationToken ct) =>
                {
                    using HttpRequestMessage missing = new HttpRequestMessage(HttpMethod.Get, hub.ApiRoot + "/endpoints/nope");
                    missing.Headers.Add("Accept-Language", "fr-FR,fr;q=0.9,en;q=0.5");
                    using HttpResponseMessage notFound = await hub.SendRawAsync(missing, ct).ConfigureAwait(false);
                    MuxAssert.AreEqual(404, (int)notFound.StatusCode, "status");
                    MuxAssert.AreEqual("fr", String.Join(",", notFound.Content.Headers.ContentLanguage), "Content-Language");
                    using (JsonDocument doc = JsonDocument.Parse(await notFound.Content.ReadAsStringAsync(ct).ConfigureAwait(false)))
                    {
                        MuxAssert.AreEqual("NotFound", doc.RootElement.GetProperty("code").GetString(), "code stable");
                        MuxAssert.AreEqual("Introuvable.", doc.RootElement.GetProperty("message").GetString(), "French message");
                    }

                    using HttpRequestMessage bad = new HttpRequestMessage(HttpMethod.Post, hub.ApiRoot + "/prompts") { Content = new StringContent("{ not json", Encoding.UTF8, "application/json") };
                    bad.Headers.Add("Accept-Language", "ja");
                    using HttpResponseMessage badRequest = await hub.SendRawAsync(bad, ct).ConfigureAwait(false);
                    using (JsonDocument doc = JsonDocument.Parse(await badRequest.Content.ReadAsStringAsync(ct).ConfigureAwait(false)))
                    {
                        MuxAssert.AreEqual("BadRequest", doc.RootElement.GetProperty("code").GetString(), "code stable");
                        MuxAssert.AreEqual("InvalidJson", doc.RootElement.GetProperty("detailCode").GetString(), "detail code stable");
                        MuxAssert.AreEqual("リクエスト本文が有効な JSON ではありません。", doc.RootElement.GetProperty("message").GetString(), "detail text");
                    }
                }),

                Hub("HttpEnglishUnchanged", "Without Accept-Language, and for an anonymous 401, the English message is unchanged", async (EndpointTestHub hub, CancellationToken ct) =>
                {
                    using HttpRequestMessage bad = new HttpRequestMessage(HttpMethod.Post, hub.ApiRoot + "/prompts") { Content = new StringContent("{ not json", Encoding.UTF8, "application/json") };
                    using HttpResponseMessage badRequest = await hub.SendRawAsync(bad, ct).ConfigureAwait(false);
                    MuxAssert.IsFalse(badRequest.Content.Headers.ContentLanguage.Any(), "no Content-Language");
                    using (JsonDocument doc = JsonDocument.Parse(await badRequest.Content.ReadAsStringAsync(ct).ConfigureAwait(false)))
                    {
                        MuxAssert.Contains("The request body is not valid JSON", doc.RootElement.GetProperty("message").GetString() ?? String.Empty, "English detail kept");
                    }

                    using HttpClient anonymous = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
                    using HttpRequestMessage spanish = new HttpRequestMessage(HttpMethod.Get, hub.ApiRoot + "/endpoints");
                    spanish.Headers.Add("Accept-Language", "es");
                    using HttpResponseMessage refused = await anonymous.SendAsync(spanish, ct).ConfigureAwait(false);
                    MuxAssert.AreEqual(401, (int)refused.StatusCode, "anonymous refused");
                    using (JsonDocument doc = JsonDocument.Parse(await refused.Content.ReadAsStringAsync(ct).ConfigureAwait(false)))
                    {
                        MuxAssert.AreEqual("Unauthorized", doc.RootElement.GetProperty("code").GetString(), "code stable");
                        MuxAssert.AreEqual(TextCatalog.ForLocale("es")["errors.Unauthorized"], doc.RootElement.GetProperty("message").GetString(), "Spanish 401");
                    }
                }),
            });
        }

        private static TestCaseDescriptor Hub(string id, string name, Func<EndpointTestHub, CancellationToken, Task> body)
        {
            return new TestCaseDescriptor(SuiteId, id, name, async (CancellationToken ct) =>
            {
                using EndpointTestHub hub = new EndpointTestHub();
                await body(hub, ct).ConfigureAwait(false);
            });
        }
    }
}
