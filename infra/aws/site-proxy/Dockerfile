# syntax=docker/dockerfile:1
# The site proxy's image (system design D36): nginx and one configuration template, no RUN step, so
# building it for linux/arm64 needs no emulation (D34). The bucket's host name comes from the task's
# environment at startup; the image's entrypoint fills it in with envsubst.
FROM nginx:1.30.8-alpine
# The entrypoint exports the task's DNS servers from /etc/resolv.conf as NGINX_LOCAL_RESOLVERS.
ENV NGINX_ENTRYPOINT_LOCAL_RESOLVERS=1
# Rendered over the image's own conf.d/default.conf.
COPY default.conf.template /etc/nginx/templates/default.conf.template
