using FluentValidation;
using InventoMIS.Core.Contracts;

namespace InventoMIS.Api.Validation;

public class CustomerDtoValidator : AbstractValidator<CustomerDto>
{
    public CustomerDtoValidator()
    {
        RuleFor(x => x.CompanyName).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Email).EmailAddress().When(x => !string.IsNullOrEmpty(x.Email));
        RuleFor(x => x.CreditLimit).GreaterThanOrEqualTo(0);
        RuleFor(x => x.District).MaximumLength(100);
    }
}

public class SupplierDtoValidator : AbstractValidator<SupplierDto>
{
    public SupplierDtoValidator()
    {
        RuleFor(x => x.CompanyName).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Email).EmailAddress().When(x => !string.IsNullOrEmpty(x.Email));
    }
}

public class ItemDtoValidator : AbstractValidator<ItemDto>
{
    public ItemDtoValidator()
    {
        RuleFor(x => x.Code).NotEmpty().MaximumLength(50);
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
        RuleFor(x => x.DefaultCostPrice).GreaterThanOrEqualTo(0);
        RuleFor(x => x.DefaultSellingPrice).GreaterThanOrEqualTo(0);
        RuleFor(x => x.UnitsPerCarton).GreaterThan(0).When(x => x.UnitsPerCarton is not null);
        RuleForEach(x => x.Variants).ChildRules(v =>
        {
            v.RuleFor(x => x.ColorName).NotEmpty().MaximumLength(100);
        });
        RuleFor(x => x.Variants)
            .Must(v => v.Select(x => $"{x.ColorName.Trim()}|{x.SizeRange}").Distinct().Count() == v.Count)
            .WithMessage("Variants must be unique per color + size.");
    }
}
