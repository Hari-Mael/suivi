(function () {
    var pending = {};
    var nextId = 1;

    window.chrome.webview.addEventListener("message", function (event) {
        var reply = event.data;
        var handler = pending[reply.id];
        if (!handler) {
            return;
        }
        delete pending[reply.id];
        if (reply.ok) {
            handler.resolve(reply.result);
        } else {
            handler.reject(new Error(reply.error));
        }
    });

    window.suiviBridge = {
        call: function (method, args) {
            return new Promise(function (resolve, reject) {
                var id = nextId++;
                pending[id] = { resolve: resolve, reject: reject };
                window.chrome.webview.postMessage(JSON.stringify({ id: id, method: method, args: args || [] }));
            });
        }
    };
})();
