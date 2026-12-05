// CloudFront Function (cloudfront-js-2.0) on the default behavior's viewer request (R5, FR-017): an
// app route, a URI whose last segment has no ".", is answered with the SPA fallback page 200.html.
function handler(event) {
  var request = event.request;
  var last = request.uri.split('/').pop();
  if (last.indexOf('.') === -1) {
    request.uri = '/200.html';
  }
  return request;
}
