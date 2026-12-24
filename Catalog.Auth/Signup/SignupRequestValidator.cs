namespace Catalog.Auth.Signup;

internal sealed class SignUpRequestValidator : AbstractValidator<SignupRequest>
{
    public SignUpRequestValidator()
    {
        RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(254);
        RuleFor(x => x.Password).NotEmpty().MinimumLength(12).MaximumLength(128);
        RuleFor(x => x.Fullname).NotEmpty().MaximumLength(20);
    }
}