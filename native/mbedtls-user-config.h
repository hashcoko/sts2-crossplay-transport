/*
 * User-extra defines layered on top of mbedtls's default config. Included
 * by mbedtls via -DMBEDTLS_USER_CONFIG_FILE=... at cmake time.
 *
 * libdatachannel's DTLS-SRTP transport requires these symbols
 * (mbedtls_dtls_srtp_info, MBEDTLS_TLS_SRTP_*, etc.) which mbedtls ships
 * but does NOT enable in mbedtls_config.h by default.
 */

#define MBEDTLS_SSL_DTLS_SRTP
