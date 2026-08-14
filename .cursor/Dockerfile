FROM mcr.microsoft.com/dotnet/sdk:10.0-bookworm-slim

RUN apt-get update \
    && apt-get install -y --no-install-recommends git curl ca-certificates \
    && rm -rf /var/lib/apt/lists/* \
    && useradd --create-home --shell /bin/bash --uid 1000 ubuntu

USER ubuntu
WORKDIR /home/ubuntu
