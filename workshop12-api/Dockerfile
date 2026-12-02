FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build

WORKDIR /src

COPY ["workshop12-api.csproj", "./"]

RUN dotnet restore "workshop12-api.csproj"

COPY . .

RUN dotnet publish "workshop12-api.csproj" -c Release -o /app/publish --no-restore


FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final

WORKDIR /app

COPY --from=build /app/publish .

EXPOSE 8080

ENTRYPOINT [ "dotnet", "workshop12-api.dll" ]
