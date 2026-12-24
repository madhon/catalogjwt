namespace Catalog.API.Web.API.Validators;

using Catalog.API.Application.Features.Products;
using FluentValidation;

internal sealed class AddProductValidator : AbstractValidator<AddProductRequest>
{
    public AddProductValidator()
    {
        RuleFor(x => x.BrandId)
            .NotNull()
            .WithMessage("BrandId is required.")
            .Must(id => id is not null && id.Value > 0)
            .WithMessage("BrandId must be greater than 0.");

        RuleFor(x => x.Name)
            .NotEmpty()
            .WithMessage("Product name is required.")
            .MaximumLength(50)
            .WithMessage("Product name must be 50 characters or fewer.");

        RuleFor(x => x.Description)
            .NotEmpty()
            .WithMessage("Product description is required.")
            .MaximumLength(2000)
            .WithMessage("Product description must be 2000 characters or fewer.");

        RuleFor(x => x.Price)
            .GreaterThan(0)
            .WithMessage("Product price must be greater than 0.");

        RuleFor(x => x.PictureUri)
            .Must(BeSafeHttpsUri)
            .When(x => x.PictureUri is not null && !string.IsNullOrWhiteSpace(x.PictureUri.OriginalString))
            .WithMessage("PictureUri must be a valid HTTPS URL (max 2048 characters).");
    }

    private static bool BeSafeHttpsUri(Uri? uri)
    {
        if (uri is null || !uri.IsAbsoluteUri)
        {
            return false;
        }

        if (!string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (uri.AbsoluteUri.Length > 2048)
        {
            return false;
        }

        // Reject loopback / link-local / raw IP literals if not expected
        if (uri.HostNameType is UriHostNameType.IPv4 or UriHostNameType.IPv6 || uri.IsLoopback)
        {
            return false;
        }

        return true;
    }
}
