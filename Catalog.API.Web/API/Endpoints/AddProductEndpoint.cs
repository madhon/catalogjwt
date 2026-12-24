namespace Catalog.API.Web.API.Endpoints;

using System.Threading.Channels;
using Catalog.API.Application.Features.Products;
using Microsoft.EntityFrameworkCore;

internal static class AddProductEndpoint
{
    public static IEndpointRouteBuilder MapAddProductEndpoint(this IEndpointRouteBuilder app)
    {
        app.MapPost("addProduct",
                async Task<Results<Ok, ProblemHttpResult, UnauthorizedHttpResult, ValidationProblem>>
                    (
                        AddProductRequest request,
                        IValidator<AddProductRequest> validator,
                        ICatalogDbContext catalogContext,
                        Channel<Product> productChannel,
                        ProductMapper mapper,
                        CancellationToken ct
                    )
                    =>
                {
                    var validationResult = await validator.ValidateAsync(request, ct).ConfigureAwait(false);
                    if (!validationResult.IsValid)
                    {
                        return TypedResults.ValidationProblem(validationResult.ToDictionary());
                    }

                    var brandExists = await catalogContext.Brands
                        .AsNoTracking()
                        .AnyAsync(b => b.Id == request.BrandId, ct)
                        .ConfigureAwait(false);

                    if (!brandExists)
                    {
                        return TypedResults.ValidationProblem(new Dictionary<string, string[]>(StringComparer.Ordinal)
                        {
                            [nameof(request.BrandId)] = ["The specified BrandId does not exist."],
                        });
                    }

                    var item = mapper.MapAddProductRequestToProduct(request);
                    item.Brand = null;

                    if (item.PictureUri is not null && string.IsNullOrWhiteSpace(item.PictureUri.OriginalString))
                    {
                        item.PictureUri = null;
                    }

                    await productChannel.Writer.WriteAsync(item, ct).ConfigureAwait(false);

                    return TypedResults.Ok();
                })
            .WithName("products.add")
            .WithTags("products")
            .Produces<Ok>()
            .Produces<UnauthorizedHttpResult>()
            .ProducesValidationProblem()
            .ProducesProblem(400)
            .RequireAuthorization("CatalogWrite");
        return app;
    }
}
