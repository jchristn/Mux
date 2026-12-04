namespace Mux.Server.Documentation
{
    using System;
    using WatsonWebserver.Core.OpenApi;
    using static Mux.Server.Documentation.OpenApiBuilders;

    /// <summary>
    /// The OpenAPI metadata for one configuration record collection's five per-record routes: paged list, read,
    /// create, replace, and delete. Each tag's ApiDoc class builds one with <see cref="For"/>.
    /// </summary>
    internal sealed class RecordRouteDocs
    {
        internal Action<OpenApiRouteMetadata> List { get; private set; } = m => { };

        internal Action<OpenApiRouteMetadata> Get { get; private set; } = m => { };

        internal Action<OpenApiRouteMetadata> Create { get; private set; } = m => { };

        internal Action<OpenApiRouteMetadata> Replace { get; private set; } = m => { };

        internal Action<OpenApiRouteMetadata> Delete { get; private set; } = m => { };

        /// <summary>
        /// Build the metadata for a collection.
        /// </summary>
        /// <param name="tag">The OpenAPI tag.</param>
        /// <param name="noun">The record noun, for example <c>prompt profile</c>.</param>
        /// <param name="schema">The record's component schema name.</param>
        /// <param name="stem">The operation id stem, for example <c>PromptProfile</c>.</param>
        /// <param name="sortFields">The sort fields the list accepts.</param>
        /// <param name="notes">Extra description for writes (secret handling, side effects), or empty.</param>
        /// <returns>The metadata.</returns>
        internal static RecordRouteDocs For(string tag, string noun, string schema, string stem, string sortFields, string notes)
        {
            string idText = "The " + noun + " id; a name is accepted too.";
            return new RecordRouteDocs
            {
                List = m => Paged(Sec(Init(m, tag, "List " + noun + "s",
                    "Returns a page of " + noun + "s, each with its id and revision.", "list" + stem + "s")), sortFields)
                    .WithResponse(200, OkList(schema))
                    .WithResponse(400, BadRequest())
                    .WithResponse(401, Unauthorized()),
                Get = m => Sec(Init(m, tag, "Read a " + noun,
                    "Returns one " + noun + ". The `ETag` header carries its revision for `If-Match`.", "get" + stem))
                    .WithParameter(PathParam("id", idText))
                    .WithResponse(200, Ok(schema))
                    .WithResponse(401, Unauthorized())
                    .WithResponse(404, NotFound()),
                Create = m => Sec(Init(m, tag, "Create a " + noun,
                    "Adds one " + noun + " and returns it with its new id. A duplicate name is refused with 409. " + notes, "create" + stem))
                    .WithRequestBody(Body(schema, "The " + noun + "; `id` and `revision` are ignored."))
                    .WithResponse(201, Created(schema))
                    .WithResponse(400, BadRequest())
                    .WithResponse(401, Unauthorized())
                    .WithResponse(409, Conflict()),
                Replace = m => Sec(Init(m, tag, "Replace a " + noun,
                    "Replaces one " + noun + ", keeping its id. With `If-Match`, a stale revision is refused with 412. " + notes, "replace" + stem))
                    .WithParameter(PathParam("id", idText))
                    .WithParameter(IfMatch())
                    .WithRequestBody(Body(schema, "The " + noun + "."))
                    .WithResponse(200, Ok(schema))
                    .WithResponse(400, BadRequest())
                    .WithResponse(401, Unauthorized())
                    .WithResponse(404, NotFound())
                    .WithResponse(409, Conflict())
                    .WithResponse(412, PreconditionFailed()),
                Delete = m => Sec(Init(m, tag, "Delete a " + noun,
                    "Deletes one " + noun + " and returns it. With `If-Match`, a stale revision is refused with 412.", "delete" + stem))
                    .WithParameter(PathParam("id", idText))
                    .WithParameter(IfMatch())
                    .WithResponse(200, Ok(schema))
                    .WithResponse(401, Unauthorized())
                    .WithResponse(404, NotFound())
                    .WithResponse(412, PreconditionFailed())
            };
        }
    }
}
