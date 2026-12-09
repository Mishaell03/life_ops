using PhoneNumbers;
using Shared.Infrastructure.Errors;

namespace AuthService.Security;

public static class PhoneNormalizer
{
    private static readonly PhoneNumberUtil Util =
        PhoneNumberUtil.GetInstance();

    public static string Normalize(string phone)
    {
        if (string.IsNullOrWhiteSpace(phone) || !phone.Trim().StartsWith('+'))
        {
            throw new BackendException("BAD_REQUEST");
        }

        try
        {
            var parsed = Util.Parse(phone.Trim(), null);

            if (!Util.IsValidNumber(parsed) || !string.IsNullOrEmpty(parsed.Extension))
            {
                throw new BackendException("BAD_REQUEST");
            }

            return Util.Format(parsed, PhoneNumberFormat.E164);
        }

        catch (NumberParseException)
        {
            throw new BackendException("BAD_REQUEST");
        }
    }
}