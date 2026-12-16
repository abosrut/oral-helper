void *speech_create(const char *model, const char *libs);
void speech_free(void *context);
int speech_text(void *context, const float *pcm, int count, const char *language, char *result, int capacity, float *certainty);
