FROM mcr.microsoft.com/dotnet/sdk:10.0-alpine AS build
WORKDIR /src

COPY Directory.Build.props ./
COPY Sms.slnx ./
COPY src/Sms.Domain/Sms.Domain.csproj src/Sms.Domain/
COPY src/Sms.Contracts/Sms.Contracts.csproj src/Sms.Contracts/
COPY src/Sms.Application/Sms.Application.csproj src/Sms.Application/
COPY src/Sms.Infrastructure/Sms.Infrastructure.csproj src/Sms.Infrastructure/
COPY src/Sms.Api/Sms.Api.csproj src/Sms.Api/

RUN dotnet restore src/Sms.Api/Sms.Api.csproj

COPY src/ src/
RUN dotnet publish src/Sms.Api/Sms.Api.csproj -c Release -o /app/publish /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0-alpine AS runtime
RUN apk add --no-cache icu-libs tzdata wget krb5-libs
ENV DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=false
ENV TZ=Asia/Dhaka
ENV ASPNETCORE_HTTP_PORTS=8080

WORKDIR /app
COPY --from=build /app/publish .
USER $APP_UID
EXPOSE 8080

ENTRYPOINT ["dotnet", "Sms.Api.dll"]
