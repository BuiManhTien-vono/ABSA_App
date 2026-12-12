# Multi-stage build cho .NET 10 Modular Monolith WebApi (Non-root hardened)
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Copy solution, Central Package Management và các csproj để tối ưu layer cache
COPY ["HigenAbsa.slnx", "./"]
COPY ["Directory.Build.props", "./"]
COPY ["Directory.Packages.props", "./"]
COPY ["src/Host/HigenAbsa.WebApi/HigenAbsa.WebApi.csproj", "src/Host/HigenAbsa.WebApi/"]
COPY ["src/Host/HigenAbsa.InferenceWorker/HigenAbsa.InferenceWorker.csproj", "src/Host/HigenAbsa.InferenceWorker/"]
COPY ["src/Shared/HigenAbsa.SharedKernel/HigenAbsa.SharedKernel.csproj", "src/Shared/HigenAbsa.SharedKernel/"]
COPY ["src/Infrastructure/HigenAbsa.Infrastructure/HigenAbsa.Infrastructure.csproj", "src/Infrastructure/HigenAbsa.Infrastructure/"]
COPY ["src/Modules/Security/HigenAbsa.Modules.Security/HigenAbsa.Modules.Security.csproj", "src/Modules/Security/HigenAbsa.Modules.Security/"]
COPY ["src/Modules/CoreSync/HigenAbsa.Modules.CoreSync/HigenAbsa.Modules.CoreSync.csproj", "src/Modules/CoreSync/HigenAbsa.Modules.CoreSync/"]
COPY ["src/Modules/Inference/HigenAbsa.Modules.Inference/HigenAbsa.Modules.Inference.csproj", "src/Modules/Inference/HigenAbsa.Modules.Inference/"]
COPY ["src/Modules/Engagement/HigenAbsa.Modules.Engagement/HigenAbsa.Modules.Engagement.csproj", "src/Modules/Engagement/HigenAbsa.Modules.Engagement/"]
COPY ["src/Modules/Reporting/HigenAbsa.Modules.Reporting/HigenAbsa.Modules.Reporting.csproj", "src/Modules/Reporting/HigenAbsa.Modules.Reporting/"]
COPY ["tests/HigenAbsa.UnitTests/HigenAbsa.UnitTests.csproj", "tests/HigenAbsa.UnitTests/"]

RUN dotnet restore "HigenAbsa.slnx"

COPY . .
WORKDIR "/src/src/Host/HigenAbsa.WebApi"
RUN dotnet publish "HigenAbsa.WebApi.csproj" -c Release -o /app/publish /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app

# Cài font Unicode tiếng Việt phục vụ ClosedXML & QuestPDF trên Linux Docker
RUN apt-get update \
    && apt-get install -y --no-install-recommends fontconfig fonts-dejavu-core \
    && rm -rf /var/lib/apt/lists/*

COPY --from=build /app/publish .

ENV ASPNETCORE_URLS=http://+:5058
EXPOSE 5058

# Chạy container với quyền non-root mặc định của .NET runtime image (tạo sẵn thư mục DataProtection-Keys)
RUN mkdir -p /home/app/.aspnet/DataProtection-Keys && chown -R $APP_UID:$APP_UID /home/app/.aspnet
USER $APP_UID

HEALTHCHECK --interval=30s --timeout=5s --start-period=20s --retries=3 \
  CMD bash -c 'exec 3<>/dev/tcp/127.0.0.1/5058 && printf "GET /health/live HTTP/1.1\r\nHost: localhost\r\nConnection: close\r\n\r\n" >&3 && grep -q "200 OK" <&3'

ENTRYPOINT ["dotnet", "HigenAbsa.WebApi.dll"]
