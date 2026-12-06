# One Dockerfile, two services:  --build-arg PROJECT=MultiPurposeEvent.Api   or   PROJECT=MultiPurposeEvent.Mcp
FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
ARG PROJECT=MultiPurposeEvent.Api
WORKDIR /src
COPY . .
RUN dotnet publish src/${PROJECT} -c Release -o /app

FROM mcr.microsoft.com/dotnet/aspnet:11.0
ARG PROJECT=MultiPurposeEvent.Api
ENV PROJECT_DLL=${PROJECT}.dll
WORKDIR /app
COPY --from=build /app .
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
ENTRYPOINT ["sh", "-c", "dotnet $PROJECT_DLL"]
