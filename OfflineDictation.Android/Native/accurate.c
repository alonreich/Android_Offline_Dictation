// Small wrapper around transcribe.cpp (MIT), so C# does not need to copy its structs.
#define _GNU_SOURCE
#include <sched.h>
#include <stdbool.h>
#include <string.h>
#include "transcribe.h"

static void quiet(transcribe_log_level level, const char * msg, void * user) { (void) level; (void) msg; (void) user; }

static bool cancelled(void * flag) { return *(volatile int *) flag != 0; }

__attribute__((visibility("default"))) int accurate_open(const char * path, int threads, struct transcribe_session ** out) {
    transcribe_log_set(quiet, 0);
    // Fast cores only; threads made by the engine copy this. It is only a speed-up, so failure is fine.
    cpu_set_t fast;
    CPU_ZERO(&fast);
    for (int i = 4; i < 8; i++) CPU_SET(i, &fast);
    sched_setaffinity(0, sizeof fast, &fast);
    int status = transcribe_init_backends_default();
    if (status) return status;
    struct transcribe_model_load_params load;
    transcribe_model_load_params_init(&load);
    load.backend = TRANSCRIBE_BACKEND_CPU;
    struct transcribe_session_params session;
    transcribe_session_params_init(&session);
    session.n_threads = threads;
    return transcribe_open(path, &load, &session, out);
}

__attribute__((visibility("default"))) int accurate_run(struct transcribe_session * s, const char * language, const float * pcm, int count, int * cancel, const char ** text) {
    struct transcribe_run_params run;
    transcribe_run_params_init(&run);
    run.language = language;
    transcribe_set_abort_callback(s, cancelled, cancel);
    int status = transcribe_run(s, pcm, count, &run);
    transcribe_set_abort_callback(s, 0, 0);
    *text = status ? 0 : transcribe_full_text(s);
    return status;
}

__attribute__((visibility("default"))) void accurate_close(struct transcribe_session * s) { transcribe_session_free(s); }
