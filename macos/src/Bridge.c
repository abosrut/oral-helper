#include "Bridge.h"
#include "whisper.h"
#include "ggml-backend.h"
#include <stdio.h>
#include <string.h>
static void quiet(enum ggml_log_level level,const char *text,void *user){}
void *speech_create(const char *model, const char *libs) {
    static int loaded=0;
    if (!loaded) {
        whisper_log_set(quiet,NULL);
        ggml_log_set(quiet,NULL);
        ggml_backend_load_all_from_path(libs);
        loaded=1;
    }
    struct whisper_context_params p=whisper_context_default_params();
    p.use_gpu=true;
    return whisper_init_from_file_with_params(model,p);
}
void speech_free(void *ctx) { if(ctx) whisper_free(ctx); }
int speech_text(void *ctx,const float *pcm,int count,const char *language,char *result,int capacity,float *certainty) {
    struct whisper_full_params p=whisper_full_default_params(WHISPER_SAMPLING_GREEDY);
    p.language=language;
    p.n_threads=4;
    p.no_context=true;
    p.no_timestamps=true;
    p.single_segment=true;
    p.print_progress=p.print_special=p.print_realtime=p.print_timestamps=false;
    p.suppress_blank=true; p.suppress_nst=true;
    p.greedy.best_of=1; p.temperature_inc=0;
    p.translate=false;
    if(whisper_full(ctx,p,pcm,count)) return -1;
    result[0]=0;float score=0;int n=0;
    for(int i=0;i<whisper_full_n_segments(ctx);++i) {
        if(whisper_full_get_segment_no_speech_prob(ctx,i)>.83) continue;
        strlcat(result,whisper_full_get_segment_text(ctx,i),capacity);
        for(int j=0;j<whisper_full_n_tokens(ctx,i);++j){
            if(whisper_full_get_token_id(ctx,i,j)>=whisper_token_eot(ctx))continue;
            score+=whisper_full_get_token_p(ctx,i,j);++n;
        }
    }
    *certainty=n?score/n:0;
    const char *l=whisper_lang_str(whisper_full_lang_id(ctx));
    return l && !strcmp(l,"uk") ? 1 : (l && !strcmp(l,"ru") ? 2 : 0);
}
