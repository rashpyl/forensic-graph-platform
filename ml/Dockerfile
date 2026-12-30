# The ML module as a one-shot job: trains the event-link model on the recorded links of
# the database and stores the suggestions the application shows (fgml.events.suggest).
# Build context: the ml/ folder.

FROM python:3.12-slim
WORKDIR /app
COPY requirements.lock ./
RUN pip install --no-cache-dir -r requirements.lock \
 && useradd --uid 10001 --no-create-home fgml
COPY fgml ./fgml
ENV PYTHONPATH=/app PYTHONDONTWRITEBYTECODE=1
USER fgml
ENTRYPOINT ["python", "-m", "fgml.events.suggest"]
