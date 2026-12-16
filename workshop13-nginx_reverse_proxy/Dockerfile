FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build

WORKDIR /src

COPY ["workshop13-nginx_reverse_proxy.csproj", "./"]

RUN dotnet restore "workshop13-nginx_reverse_proxy.csproj"

COPY . .

RUN dotnet publish "workshop13-nginx_reverse_proxy.csproj" -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final

WORKDIR /app

COPY --from=build /app/publish .

EXPOSE 8080

ENTRYPOINT [ "dotnet", "workshop13-nginx_reverse_proxy.dll" ]