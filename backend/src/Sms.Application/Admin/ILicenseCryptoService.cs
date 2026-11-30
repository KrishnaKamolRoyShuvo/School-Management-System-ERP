namespace Sms.Application.Admin;

public interface ILicenseCryptoService
{
    string KeyId { get; }
    string SignPayload(string canonicalPayloadJson);
    bool VerifyPayload(string canonicalPayloadJson, string signatureBase64);
}
