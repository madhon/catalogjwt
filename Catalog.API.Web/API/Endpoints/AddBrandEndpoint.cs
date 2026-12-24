namespace Catalog.API.Web.API.Endpoints;

internal static class AddBrandEndpoint
{
    public static IEndpointRouteBuilder MapAddBrandEndpoint(this IEndpointRouteBuilder app)
    {
        app.MapPost("addBrand",
                async Task<Results<Ok, ProblemHttpResult, UnauthorizedHttpResult, ValidationProblem>>
                    (
                        AddBrandRequest request,
                        BrandMapper mapper,
                        ICatalogDbContext catalogContext,
                        IValidator<AddBrandRequest> validator,
                        CancellationToken ct
                    )
                    =>
                {
                    var validationResult = await validator.ValidateAsync(request, ct).ConfigureAwait(false);
                    if (!validationResult.IsValid)
                    {
                        return TypedResults.ValidationProblem(validationResult.ToDictionary());
                    }

                    var item = mapper.MapAddBrandRequestToBrand(request);

                    catalogContext.Brands.Add(item);
                    await catalogContext.SaveChangesAsync(ct).ConfigureAwait(false);

                    return TypedResults.Ok();
                })
            .WithName("brands.add")
            .WithTags("brands")
            .Produces<Ok>()
            .Produces<UnauthorizedHttpResult>()
            .ProducesValidationProblem()
            .ProducesProblem(400)
            .RequireAuthorization("CatalogWrite");

        return app;
    }
}
