namespace Catalog.API.Web.API.Validators;

using Catalog.API.Web.API.Endpoints.Requests;
using FluentValidation;

internal sealed class AddBrandValidator : AbstractValidator<AddBrandRequest>
{
    public AddBrandValidator()
    {
        RuleFor(x => x.BrandName)
            .NotEmpty()
            .WithMessage("Brand Name is Required")
            .MinimumLength(2)
            .WithMessage("Brand Name is too short")
            .MaximumLength(100)
            .WithMessage("Brand Name must be 100 characters or fewer");

        RuleFor(x => x.Description)
            .NotEmpty()
            .WithMessage("Brand Description is Required")
            .MinimumLength(2)
            .WithMessage("Brand Description is too short")
            .MaximumLength(2000)
            .WithMessage("Brand Description must be 2000 characters or fewer");
    }
}