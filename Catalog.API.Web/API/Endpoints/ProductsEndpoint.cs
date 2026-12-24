namespace Catalog.API.Web.API.Endpoints;

using Catalog.API.Application.Features.ListProducts;
using Catalog.API.Web.API.ViewModel;
using Mediator;
using Microsoft.AspNetCore.Authorization;

internal static class ProductsEndpoint
{
    private const int MaxPageSize = 100;
    private const int MaxPageIndex = 10_000;

	public static IEndpointRouteBuilder MapProductsEndpoint(this IEndpointRouteBuilder app)
	{
		app.MapGet("products/{pageSize:int}/{pageIndex:int}", [Authorize(Roles = "read")]
				async Task<Results<Ok<PaginatedItemsViewModel<Product>>, ProblemHttpResult, UnauthorizedHttpResult>>
					(
						int pageSize,
						int pageIndex,
						IMediator mediator,
						CancellationToken ct
					)
					=>
				{
                if (pageSize is <= 0 or > MaxPageSize ||
                      pageIndex is < 0 or > MaxPageIndex)
                {
                    return TypedResults.Problem(
                            detail: $"pageSize must be between 1 and {MaxPageSize}, and pageIndex must be between 0 and {MaxPageIndex}.",
                            statusCode: StatusCodes.Status400BadRequest,
                            title: "Invalid paging parameters");
                }

                var response = await mediator.Send(new ListProductsRequest(pageIndex, pageSize), ct);
                var model = new PaginatedItemsViewModel<Product>(pageIndex, pageSize, response.TotalItems, response.Items);
                return TypedResults.Ok(model);
				})
			.WithName("products.get")
			.WithTags("products")
			.Produces<PaginatedItemsViewModel<Product>>(StatusCodes.Status200OK, "application/json")
			.Produces<UnauthorizedHttpResult>()
			.ProducesProblem(StatusCodes.Status400BadRequest)
            .RequireAuthorization("CatalogRead");

		return app;
	}
}
