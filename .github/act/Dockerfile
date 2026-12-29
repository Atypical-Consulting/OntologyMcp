# The act image plus ICU. GitHub's runners have it, dotnet aborts without it, and running in
# invariant mode instead fails the tests on accented French text.
FROM catthehacker/ubuntu:act-latest
RUN apt-get update && apt-get install -y --no-install-recommends libicu-dev && rm -rf /var/lib/apt/lists/*
